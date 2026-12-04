// The .png maker: turns a PNG, ICO, WebP, AVIF, JPG or BMP (or GIF, TIFF) picture into a PNG, optionally with its
// plain background removed, trimmed to the logo, made square and given transparent space around it.
//
// Background removal: the background colour is the most common colour along the picture's edge. Every pixel
// close to it that is connected to the edge becomes transparent (with "inside shapes too", every close pixel
// anywhere). Anti-aliased pixels along the cut are un-mixed from the background, so edges stay smooth and keep
// no light (or dark) halo on any backdrop.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows.Media.Imaging;

internal static class PngMaker
{
	public class Options
	{
		public bool Remove = true;
		public bool Inside;
		public bool Trim = true;
		public bool Square;           // pad the shorter side with transparency so the PNG is square
		public int Space;             // transparent space added around the picture, in % of its width and height
	}

	public class Result
	{
		public Img Image;
		public int SourceW, SourceH;
		public int ContentW, ContentH;  // the picture's size before space was added
		public bool Removed;          // a background was taken out
		public bool AlreadyClear;     // the picture's edge was already transparent
		public byte BgR, BgG, BgB;
		public int InsideLeft;        // enclosed pixels of the background colour that were kept (see Options.Inside)
	}

	/// <summary>The largest picture in the file (an ICO holds several).</summary>
	public static Img LoadLargest(string path) =>
		IconBuilder.Load(path).OrderByDescending(f => (long)f.W * f.H).First();

	public static Result Make(Img src, Options o)
	{
		var r = new Result { SourceW = src.W, SourceH = src.H };
		Img img = new Img(src.W, src.H);
		Buffer.BlockCopy(src.Px, 0, img.Px, 0, src.Px.Length);
		if (o.Remove) RemoveBackground(img, o.Inside, r);
		if (o.Trim) img = Trim(img);
		r.ContentW = img.W;
		r.ContentH = img.H;
		if (o.Square) img = MakeSquare(img);
		if (o.Space > 0) img = AddSpace(img, o.Space);
		r.Image = img;
		return r;
	}

	private static void RemoveBackground(Img img, bool inside, Result r)
	{
		int w = img.W, h = img.H, n = w * h;
		byte[] p = img.Px;

		// the edge pixels
		var edge = new List<int>();
		for (int x = 0; x < w; x++) { edge.Add(x); if (h > 1) edge.Add((h - 1) * w + x); }
		for (int y = 1; y < h - 1; y++) { edge.Add(y * w); if (w > 1) edge.Add(y * w + w - 1); }

		if (edge.Count(i => p[i * 4 + 3] < 128) * 2 > edge.Count)
		{
			r.AlreadyClear = true;
			return;
		}

		// the most common edge colour (in steps of 8 per channel), averaged over the pixels of that step
		var buckets = new Dictionary<int, int>();
		foreach (int i in edge)
		{
			if (p[i * 4 + 3] < 128) continue;
			int key = (p[i * 4 + 2] >> 3) << 10 | (p[i * 4 + 1] >> 3) << 5 | (p[i * 4] >> 3);
			buckets.TryGetValue(key, out int c);
			buckets[key] = c + 1;
		}
		int mode = buckets.OrderByDescending(kv => kv.Value).First().Key;
		long sr = 0, sg = 0, sb = 0, cnt = 0;
		foreach (int i in edge)
		{
			if (p[i * 4 + 3] < 128) continue;
			int key = (p[i * 4 + 2] >> 3) << 10 | (p[i * 4 + 1] >> 3) << 5 | (p[i * 4] >> 3);
			if (key != mode) continue;
			sr += p[i * 4 + 2]; sg += p[i * 4 + 1]; sb += p[i * 4]; cnt++;
		}
		int br = (int)(sr / cnt), bg = (int)(sg / cnt), bb = (int)(sb / cnt);
		r.BgR = (byte)br; r.BgG = (byte)bg; r.BgB = (byte)bb;

		// each pixel's distance from the background: the largest channel difference
		var d = new int[n];
		for (int i = 0; i < n; i++)
		{
			int a = p[i * 4 + 3];
			int dd = Math.Max(Math.Abs(p[i * 4 + 2] - br), Math.Max(Math.Abs(p[i * 4 + 1] - bg), Math.Abs(p[i * 4] - bb)));
			d[i] = dd * a / 255; // a see-through pixel is mostly background
		}

		// how much the background itself varies (JPEG noise, a faint gradient) sets how close counts as background
		var near = edge.Select(i => d[i]).Where(v => v <= 48).OrderBy(v => v).ToList();
		int noise = near.Count > 0 ? near[(int)((near.Count - 1) * 0.98)] : 0;
		int tol = Math.Max(16, Math.Min(64, noise + 12));

		// background: close pixels reachable from the edge (or every close pixel)
		var bgMask = new bool[n];
		var queue = new Queue<int>();
		foreach (int i in edge)
			if (!bgMask[i] && d[i] <= tol) { bgMask[i] = true; queue.Enqueue(i); }
		if (inside)
			for (int i = 0; i < n; i++)
				if (!bgMask[i] && d[i] <= tol) bgMask[i] = true;
		while (queue.Count > 0)
		{
			int i = queue.Dequeue(), x = i % w, y = i / w;
			if (x > 0) Visit(i - 1);
			if (x < w - 1) Visit(i + 1);
			if (y > 0) Visit(i - w);
			if (y < h - 1) Visit(i + w);
		}
		void Visit(int j)
		{
			if (!bgMask[j] && d[j] <= tol) { bgMask[j] = true; queue.Enqueue(j); }
		}

		for (int i = 0; i < n; i++)
			if (!bgMask[i] && d[i] <= tol) r.InsideLeft++;
		r.Removed = bgMask.Any(b => b);
		if (!r.Removed) return;

		// the soft edge: foreground pixels within 2 px of the background are un-mixed from it, measured against
		// the strongest solid ("core") foreground pixel within 4 px, or, with none that close, a typical core pixel
		var soft = new bool[n];
		for (int y = 0; y < h; y++)
			for (int x = 0; x < w; x++)
			{
				int i = y * w + x;
				if (!bgMask[i] && NearBackground(bgMask, w, h, x, y, 2)) soft[i] = true;
			}
		var core = new List<int>();
		for (int i = 0; i < n; i++)
			if (!bgMask[i] && !soft[i]) core.Add(d[i]);
		core.Sort();
		int typical = core.Count > 0 ? core[core.Count / 2] : 255;

		var newA = new byte[n];
		var newC = new byte[n * 3];
		for (int y = 0; y < h; y++)
			for (int x = 0; x < w; x++)
			{
				int i = y * w + x;
				if (!soft[i]) continue;
				int dRef = 0;
				for (int yy = Math.Max(0, y - 4); yy <= Math.Min(h - 1, y + 4); yy++)
					for (int xx = Math.Max(0, x - 4); xx <= Math.Min(w - 1, x + 4); xx++)
					{
						int j = yy * w + xx;
						if (!bgMask[j] && !soft[j] && d[j] > dRef) dRef = d[j];
					}
				if (dRef == 0) dRef = typical;
				dRef = Math.Max(dRef, d[i]);
				// the colour is un-mixed with the true mix ratio; the opacity also fades to nothing at the tolerance,
				// so noise just past it (JPEG specks beside an edge) disappears instead of staying almost solid
				double mix = Math.Min(1.0, (double)d[i] / dRef);
				double alpha = dRef > tol ? Math.Max(0.0, Math.Min(1.0, (double)(d[i] - tol) / (dRef - tol))) : mix;
				alpha = Math.Max(alpha, mix * mix); // keeps genuine anti-aliasing from getting thinner
				if (alpha > 0.92) alpha = 1.0;      // solid colour with a little noise stays solid
				if (alpha < 0.06) alpha = 0.0;
				newA[i] = (byte)Math.Round(alpha * p[i * 4 + 3]);
				newC[i * 3] = Unmix(p[i * 4], bb, mix);
				newC[i * 3 + 1] = Unmix(p[i * 4 + 1], bg, mix);
				newC[i * 3 + 2] = Unmix(p[i * 4 + 2], br, mix);
			}

		for (int i = 0; i < n; i++)
		{
			if (bgMask[i])
			{
				p[i * 4] = p[i * 4 + 1] = p[i * 4 + 2] = p[i * 4 + 3] = 0;
			}
			else if (soft[i])
			{
				p[i * 4] = newC[i * 3];
				p[i * 4 + 1] = newC[i * 3 + 1];
				p[i * 4 + 2] = newC[i * 3 + 2];
				p[i * 4 + 3] = newA[i];
				if (newA[i] == 0) p[i * 4] = p[i * 4 + 1] = p[i * 4 + 2] = 0;
			}
		}
		RemoveSpecks(img);
	}

	/// <summary>
	/// Clears specks: tiny islands of visible pixels cut off from the rest, such as JPEG noise next to an edge.
	/// An island counts as a speck when it's smaller than 0.1% of the biggest one (at least 3, at most 64 pixels).
	/// </summary>
	private static void RemoveSpecks(Img img)
	{
		int w = img.W, h = img.H, n = w * h;
		byte[] p = img.Px;
		var label = new int[n];
		var sizes = new List<int> { 0 };
		var stack = new Stack<int>();
		for (int s = 0; s < n; s++)
		{
			if (label[s] != 0 || p[s * 4 + 3] == 0) continue;
			int id = sizes.Count, size = 0;
			label[s] = id;
			stack.Push(s);
			while (stack.Count > 0)
			{
				int i = stack.Pop(), x = i % w, y = i / w;
				size++;
				for (int dy = -1; dy <= 1; dy++)
					for (int dx = -1; dx <= 1; dx++)
					{
						int xx = x + dx, yy = y + dy;
						if (xx < 0 || yy < 0 || xx >= w || yy >= h) continue;
						int j = yy * w + xx;
						if (label[j] == 0 && p[j * 4 + 3] != 0) { label[j] = id; stack.Push(j); }
					}
			}
			sizes.Add(size);
		}
		if (sizes.Count <= 2) return;
		int limit = Math.Max(3, Math.Min(64, sizes.Max() / 1000));
		for (int i = 0; i < n; i++)
			if (label[i] != 0 && sizes[label[i]] < limit)
				p[i * 4] = p[i * 4 + 1] = p[i * 4 + 2] = p[i * 4 + 3] = 0;
	}

	private static bool NearBackground(bool[] bgMask, int w, int h, int x, int y, int radius)
	{
		// beyond the picture's edge counts as background: a shape that touches the edge (a circle logo) has its
		// anti-aliased rim right on it, mixed with background that's outside the picture
		if (x < radius || y < radius || x >= w - radius || y >= h - radius) return true;
		for (int yy = Math.Max(0, y - radius); yy <= Math.Min(h - 1, y + radius); yy++)
			for (int xx = Math.Max(0, x - radius); xx <= Math.Min(w - 1, x + radius); xx++)
				if (bgMask[yy * w + xx]) return true;
		return false;
	}

	/// <summary>The foreground colour that, mixed with the background at this alpha, gives the pixel's colour.</summary>
	private static byte Unmix(int c, int bgc, double alpha)
	{
		if (alpha <= 0.004) return 0;
		double f = bgc + (c - bgc) / alpha;
		return (byte)Math.Max(0, Math.Min(255, Math.Round(f)));
	}

	/// <summary>Cuts the picture down to its visible part.</summary>
	private static Img Trim(Img img)
	{
		int w = img.W, h = img.H, x0 = w, y0 = h, x1 = -1, y1 = -1;
		for (int y = 0; y < h; y++)
			for (int x = 0; x < w; x++)
				if (img.Px[(y * w + x) * 4 + 3] > 8)
				{
					if (x < x0) x0 = x;
					if (x > x1) x1 = x;
					if (y < y0) y0 = y;
					if (y > y1) y1 = y;
				}
		if (x1 < 0 || (x0 == 0 && y0 == 0 && x1 == w - 1 && y1 == h - 1)) return img;
		var o = new Img(x1 - x0 + 1, y1 - y0 + 1);
		for (int y = 0; y < o.H; y++)
			Buffer.BlockCopy(img.Px, ((y + y0) * w + x0) * 4, o.Px, y * o.W * 4, o.W * 4);
		return o;
	}

	/// <summary>The same result with transparent space added (cheap: the background isn't worked out again).</summary>
	public static Result WithSpace(Result r, int percent)
	{
		if (percent <= 0) return r;
		return new Result
		{
			Image = AddSpace(r.Image, percent), SourceW = r.SourceW, SourceH = r.SourceH, ContentW = r.ContentW, ContentH = r.ContentH,
			Removed = r.Removed, AlreadyClear = r.AlreadyClear, InsideLeft = r.InsideLeft, BgR = r.BgR, BgG = r.BgG, BgB = r.BgB,
		};
	}

	/// <summary>A square transparent canvas the size of the longer side, with the picture centred (not scaled).</summary>
	private static Img MakeSquare(Img img)
	{
		if (img.W == img.H) return img;
		int s = Math.Max(img.W, img.H);
		var o = new Img(s, s);
		int x0 = (s - img.W) / 2, y0 = (s - img.H) / 2;
		for (int y = 0; y < img.H; y++)
			Buffer.BlockCopy(img.Px, y * img.W * 4, o.Px, ((y + y0) * s + x0) * 4, img.W * 4);
		return o;
	}

	/// <summary>A bigger transparent canvas with the picture centred on it at its own size (not scaled).</summary>
	private static Img AddSpace(Img img, int percent)
	{
		int w = (int)Math.Round(img.W * (1 + percent / 100.0)), h = (int)Math.Round(img.H * (1 + percent / 100.0));
		var o = new Img(w, h);
		int x0 = (w - img.W) / 2, y0 = (h - img.H) / 2;
		for (int y = 0; y < img.H; y++)
			Buffer.BlockCopy(img.Px, y * img.W * 4, o.Px, ((y + y0) * w + x0) * 4, img.W * 4);
		return o;
	}

	public static void Save(Img img, string path)
	{
		var enc = new PngBitmapEncoder();
		enc.Frames.Add(BitmapFrame.Create(img.ToBitmap()));
		string tmp = path + ".tmp";
		using (var fs = File.Create(tmp)) enc.Save(fs);
		if (File.Exists(path)) File.Delete(path);
		File.Move(tmp, path);
	}
}
