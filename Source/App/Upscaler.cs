// AI upscale 2×, for the .png maker: a small picture's edges come out smooth instead of stair-stepped.
//
// The network is Real-ESRGAN's compact model "realesr-animevideov3" (SRVGGNetCompact: 18 3×3 convolutions with
// PReLU, 64 features, ×4 through a pixel shuffle, plus the input enlarged by nearest neighbour), made for flat
// artwork such as logos and cartoons. Weights © 2021 Xintao Wang, BSD 3-Clause licence (see README), stored here as
// 16-bit floats in the upscale.bin resource, in the order of the original state dict. It runs ×4 on the CPU and is
// then halved (each 2×2 block averaged), as Real-ESRGAN itself does for an output scale below the model's.
// A transparent picture's alpha goes through the network as a grey picture of its own.
using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

internal static class Upscaler
{
	private const int Feat = 64, Convs = 18, Scale = 4, Out = 3 * Scale * Scale;
	private const int Tile = 192, Pad = 20; // the network sees 18 px around each pixel; tiles overlap by more than that
	public const int MaxSide = 2048;        // bigger pictures don't need it, and would take minutes

	private static float[][] weights, biases, slopes; // weights per convolution as [tap][in][out]
	private static readonly object gate = new object();

	private static void Load()
	{
		lock (gate)
		{
			if (weights != null) return;
			byte[] raw;
			using (var s = typeof(Upscaler).Assembly.GetManifestResourceStream("upscale.bin"))
			{
				raw = new byte[s.Length];
				int got = 0;
				while (got < raw.Length) got += s.Read(raw, got, raw.Length - got);
			}
			int pos = 0;
			float Next()
			{
				int h = raw[pos] | raw[pos + 1] << 8;
				pos += 2;
				return HalfToFloat(h);
			}
			var w = new float[Convs][];
			var b = new float[Convs][];
			var sl = new float[Convs][];
			for (int k = 0; k < Convs; k++)
			{
				int cin = k == 0 ? 3 : Feat, cout = k == Convs - 1 ? Out : Feat;
				var t = new float[9 * cin * cout];
				for (int co = 0; co < cout; co++)          // PyTorch order: out, in, ky, kx
					for (int ci = 0; ci < cin; ci++)
						for (int tap = 0; tap < 9; tap++)
							t[(tap * cin + ci) * cout + co] = Next();
				var bias = new float[cout];
				for (int co = 0; co < cout; co++) bias[co] = Next();
				w[k] = t;
				b[k] = bias;
				if (k < Convs - 1)
				{
					var s = new float[Feat];
					for (int c = 0; c < Feat; c++) s[c] = Next();
					sl[k] = s;
				}
			}
			if (pos != raw.Length) throw new InvalidDataException("upscale.bin doesn't match the network");
			biases = b;
			slopes = sl;
			weights = w;
		}
	}

	private static float HalfToFloat(int h)
	{
		int sign = (h >> 15) & 1, exp = (h >> 10) & 31, man = h & 1023;
		float v;
		if (exp == 0) v = man * (1f / 16777216f);                        // subnormal: man × 2^-24
		else if (exp == 31) v = float.PositiveInfinity;
		else v = BitConverter.ToSingle(BitConverter.GetBytes((exp - 15 + 127) << 23 | man << 13), 0);
		return sign != 0 ? -v : v;
	}

	/// <summary>The picture at twice its width and height. progress gets 0…1; ct stops it.</summary>
	public static Img Up2(Img src, Action<double> progress, CancellationToken ct)
	{
		Load();
		int w = src.W, h = src.H, n = w * h;
		byte[] p = src.Px;
		var o = new Img(w * 2, h * 2);
		bool alpha = false;
		for (int i = 0; i < n && !alpha; i++) alpha = p[i * 4 + 3] != 255;
		int passes = alpha ? 2 : 1;

		var rgb = new float[n * 3];
		for (int i = 0; i < n; i++)
		{
			rgb[i * 3] = p[i * 4 + 2] / 255f;
			rgb[i * 3 + 1] = p[i * 4 + 1] / 255f;
			rgb[i * 3 + 2] = p[i * 4] / 255f;
		}
		Run(rgb, w, h, (x, y, r, g, bl) =>
		{
			int i = (y * o.W + x) * 4;
			o.Px[i] = ToByte(bl);
			o.Px[i + 1] = ToByte(g);
			o.Px[i + 2] = ToByte(r);
			o.Px[i + 3] = 255;
		}, f => progress?.Invoke(f / passes), ct);

		if (alpha)
		{
			var grey = new float[n * 3];
			for (int i = 0; i < n; i++) grey[i * 3] = grey[i * 3 + 1] = grey[i * 3 + 2] = p[i * 4 + 3] / 255f;
			Run(grey, w, h, (x, y, r, g, bl) => o.Px[(y * o.W + x) * 4 + 3] = ToByte((r + g + bl) / 3f),
				f => progress?.Invoke((1 + f) / passes), ct);
		}
		return o;
	}

	private static byte ToByte(float v) => (byte)Math.Max(0, Math.Min(255, (int)Math.Round(v * 255f)));

	private delegate void Put(int x, int y, float r, float g, float b);

	/// <summary>The network over the picture (RGB, 0…1, pixel after pixel), tile by tile; each ×2 pixel goes to put.</summary>
	private static void Run(float[] inp, int w, int h, Put put, Action<double> progress, CancellationToken ct)
	{
		// the tiles, each with the margin it needs (cut at the picture's edge, where the network's own zero padding
		// applies exactly as it would to the whole picture)
		var tiles = new System.Collections.Generic.List<int[]>();
		long total = 0;
		for (int ty = 0; ty < h; ty += Tile)
			for (int tx = 0; tx < w; tx += Tile)
			{
				int x0 = Math.Max(0, tx - Pad), y0 = Math.Max(0, ty - Pad);
				int x1 = Math.Min(w, tx + Tile + Pad), y1 = Math.Min(h, ty + Tile + Pad);
				tiles.Add(new[] { tx, ty, Math.Min(w, tx + Tile), Math.Min(h, ty + Tile), x0, y0, x1, y1 });
				total += (long)(x1 - x0) * (y1 - y0);
			}
		int maxW = Math.Min(w, Tile + 2 * Pad), maxH = Math.Min(h, Tile + 2 * Pad);
		var a = new float[maxW * maxH * Feat];
		var b = new float[maxW * maxH * Feat];
		long done = 0;
		foreach (int[] t in tiles)
		{
			int x0 = t[4], y0 = t[5], rw = t[6] - x0, rh = t[7] - y0;
			for (int y = 0; y < rh; y++)
				Array.Copy(inp, ((y0 + y) * w + x0) * 3, a, y * rw * 3, rw * 3);
			for (int k = 0; k < Convs; k++)
			{
				ct.ThrowIfCancellationRequested();
				Conv(a, k == 0 ? 3 : Feat, b, k == Convs - 1 ? Out : Feat, rw, rh, weights[k], biases[k], k < Convs - 1 ? slopes[k] : null);
				var swap = a; a = b; b = swap;
				progress?.Invoke((done + (double)rw * rh * (k + 1) / Convs) / total);
			}
			done += (long)rw * rh;
			// ×4 by pixel shuffle, plus the input enlarged; then each 2×2 block averaged to ×2
			for (int y = t[1]; y < t[3]; y++)
				for (int x = t[0]; x < t[2]; x++)
				{
					int li = ((y - y0) * rw + (x - x0)) * Out, ii = (y * w + x) * 3;
					for (int sy = 0; sy < 2; sy++)
						for (int sx = 0; sx < 2; sx++)
						{
							float r = 0, g = 0, bl = 0;
							for (int i = 2 * sy; i < 2 * sy + 2; i++)
								for (int j = 2 * sx; j < 2 * sx + 2; j++)
								{
									int sub = i * Scale + j;
									r += Clamp(a[li + sub] + inp[ii]);
									g += Clamp(a[li + Scale * Scale + sub] + inp[ii + 1]);
									bl += Clamp(a[li + 2 * Scale * Scale + sub] + inp[ii + 2]);
								}
							put(x * 2 + sx, y * 2 + sy, r / 4, g / 4, bl / 4);
						}
				}
		}
	}

	private static float Clamp(float v) => v < 0 ? 0 : v > 1 ? 1 : v;

	/// <summary>A 3×3 convolution (zero padding) with PReLU, over a w×h picture stored pixel after pixel.</summary>
	private static unsafe void Conv(float[] src, int cin, float[] dst, int cout, int w, int h, float[] wt, float[] bias, float[] slope)
	{
		Parallel.For(0, h, y =>
		{
			float* acc0 = stackalloc float[cout];
			float* acc1 = stackalloc float[cout];
			fixed (float* ps = src, pd = dst, pw = wt, pb = bias)
			{
				// two pixels at a time: each weight is read once for both
				for (int x = 0; x < w; x += 2)
				{
					bool two = x + 1 < w;
					for (int co = 0; co < cout; co++) acc0[co] = acc1[co] = pb[co];
					for (int ky = -1; ky <= 1; ky++)
					{
						int yy = y + ky;
						if (yy < 0 || yy >= h) continue;
						for (int kx = -1; kx <= 1; kx++)
						{
							int xa = x + kx, xb = xa + 1;
							bool okA = xa >= 0, okB = two && xb < w; // xa < w always; xb >= 0 always
							float* wtap = pw + ((ky + 1) * 3 + (kx + 1)) * cin * cout;
							float* inA = ps + ((long)yy * w + xa) * cin, inB = inA + cin;
							for (int ci = 0; ci < cin; ci++)
							{
								float va = okA ? inA[ci] : 0f, vb = okB ? inB[ci] : 0f;
								if (va == 0f && vb == 0f) continue;
								float* wr = wtap + ci * cout;
								for (int co = 0; co < cout; co += 4)
								{
									float w0 = wr[co], w1 = wr[co + 1], w2 = wr[co + 2], w3 = wr[co + 3];
									acc0[co] += va * w0; acc0[co + 1] += va * w1; acc0[co + 2] += va * w2; acc0[co + 3] += va * w3;
									acc1[co] += vb * w0; acc1[co + 1] += vb * w1; acc1[co + 2] += vb * w2; acc1[co + 3] += vb * w3;
								}
							}
						}
					}
					Store(pd + ((long)y * w + x) * cout, acc0, cout, slope);
					if (two) Store(pd + ((long)y * w + x + 1) * cout, acc1, cout, slope);
				}
			}
		});
	}

	private static unsafe void Store(float* o, float* acc, int cout, float[] slope)
	{
		if (slope == null)
			for (int c = 0; c < cout; c++) o[c] = acc[c];
		else
			for (int c = 0; c < cout; c++) { float v = acc[c]; o[c] = v >= 0 ? v : v * slope[c]; }
	}
}
