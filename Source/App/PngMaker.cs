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
		public bool Centre;           // square, centred on the biggest shape (a circle logo's circle), blank space cropped
		public int Space;             // transparent space added around the picture, in % of its width and height
		public bool Keep;             // at least the original picture's size (square: its longer side), the logo centred
	}

	public class Result
	{
		public Img Image;
		public int SourceW, SourceH;
		public int ContentW, ContentH;  // the picture's size before space was added
		public bool Removed;          // a background was taken out
		public bool AlreadyClear;     // the picture's edge was already transparent
		public byte BgR, BgG, BgB;
		public bool Round;            // Centre found a round outline and centred on it
		public int InsideLeft;        // enclosed pixels of the background colour that were kept (see Options.Inside)
		public bool Squared;          // made square (Square or Centre), so Keep keeps a square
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
		if (o.Centre)
		{
			img = CentreOnMain(img, r); // crops and squares by itself
		}
		else
		{
			if (o.Trim) img = Trim(img);
			r.ContentW = img.W;
			r.ContentH = img.H;
			if (o.Square) img = MakeSquare(img);
		}
		r.Squared = o.Centre || o.Square;
		if (o.Space > 0) img = AddSpace(img, o.Space);
		if (o.Keep) img = KeepSize(img, r);
		r.Image = img;
		return r;
	}

	/// <summary>
	/// At least as big as the original picture (when square, its longer side both ways), the result centred on a
	/// transparent canvas: a picture viewer then shows the logo at the same size as the original.
	/// </summary>
	private static Img KeepSize(Img img, Result r)
	{
		int w = r.SourceW, h = r.SourceH;
		if (r.Squared) w = h = Math.Max(w, h);
		return Pad(img, Math.Max(img.W, w), Math.Max(img.H, h));
	}

	/// <summary>A w×h transparent canvas with the picture centred on it, not scaled.</summary>
	private static Img Pad(Img img, int w, int h)
	{
		if (img.W == w && img.H == h) return img;
		var o = new Img(w, h);
		int x0 = (w - img.W) / 2, y0 = (h - img.H) / 2;
		for (int y = 0; y < img.H; y++)
			Buffer.BlockCopy(img.Px, y * img.W * 4, o.Px, ((y + y0) * w + x0) * 4, img.W * 4);
		return o;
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
				// the nearest solid ("core") pixels within 4 px: the colour this edge pixel is a blend of
				int nearest = int.MaxValue;
				long fr = 0, fg = 0, fb = 0, fn = 0;
				for (int yy = Math.Max(0, y - 4); yy <= Math.Min(h - 1, y + 4); yy++)
					for (int xx = Math.Max(0, x - 4); xx <= Math.Min(w - 1, x + 4); xx++)
					{
						int j = yy * w + xx;
						if (bgMask[j] || soft[j]) continue;
						int dist = Math.Max(Math.Abs(xx - x), Math.Abs(yy - y));
						if (dist > nearest) continue;
						if (dist < nearest) { nearest = dist; fr = fg = fb = fn = 0; }
						fr += p[j * 4 + 2]; fg += p[j * 4 + 1]; fb += p[j * 4]; fn++;
					}
				bool besideSolid = nearest <= 3; // beside solid logo: a real anti-aliased edge
				double mix;
				if (fn > 0)
				{
					// how far the pixel lies from the background towards that colour (a projection), so a pale colour's
					// edge is measured against the pale colour, not against a strong colour nearby
					double ur = fr / (double)fn - br, ug = fg / (double)fn - bg, ub = fb / (double)fn - bb;
					double uu = ur * ur + ug * ug + ub * ub;
					double vr = p[i * 4 + 2] - br, vg = p[i * 4 + 1] - bg, vb = p[i * 4] - bb;
					mix = uu >= tol * tol ? (vr * ur + vg * ug + vb * ub) / uu : 1.0;
					mix = Math.Max(0.0, Math.Min(1.0, mix));
				}
				else
				{
					mix = Math.Min(1.0, (double)d[i] / Math.Max(typical, d[i]));
				}
				// the colour is un-mixed with that ratio. On a real edge the opacity is that same ratio, so the PNG over the
				// old background gives back the original; a stray pixel with no solid logo beside it (JPEG noise) fades to
				// nothing at the tolerance instead, so it doesn't stay as a visible speck
				int dRef = Math.Max(typical, d[i]);
				double alpha = besideSolid || dRef <= tol ? mix : Math.Max(0.0, Math.Min(1.0, (double)(d[i] - tol) / (dRef - tol)));
				if (alpha > 0.97) alpha = 1.0; // solid colour with a little noise stays solid
				if (alpha < 0.04) alpha = 0.0;
				newA[i] = (byte)Math.Round(alpha * p[i * 4 + 3]);
				newC[i * 3] = Unmix(p[i * 4], bb, mix);
				newC[i * 3 + 1] = Unmix(p[i * 4 + 1], bg, mix);
				newC[i * 3 + 2] = Unmix(p[i * 4 + 2], br, mix);
			}

		// the outermost anti-aliased ring: background-close pixels touching the logo still hold a little of its colour.
		// Cutting them to nothing leaves a stair-stepped outline, so they keep the faint opacity they really have
		// (only where it stands out from the background's own noise)
		var fringeA = new byte[n];
		var fringeC = new byte[n * 3];
		for (int y = 0; y < h; y++)
			for (int x = 0; x < w; x++)
			{
				int i = y * w + x;
				if (!bgMask[i] || d[i] == 0) continue;
				bool touches = false;
				for (int yy = Math.Max(0, y - 1); yy <= Math.Min(h - 1, y + 1) && !touches; yy++)
					for (int xx = Math.Max(0, x - 1); xx <= Math.Min(w - 1, x + 1); xx++)
					{
						int j = yy * w + xx;
						if (!bgMask[j] && (!soft[j] || newA[j] > 0)) { touches = true; break; }
					}
				if (!touches) continue;
				int nearest = int.MaxValue;
				long fr = 0, fg = 0, fb = 0, fn = 0;
				for (int yy = Math.Max(0, y - 4); yy <= Math.Min(h - 1, y + 4); yy++)
					for (int xx = Math.Max(0, x - 4); xx <= Math.Min(w - 1, x + 4); xx++)
					{
						int j = yy * w + xx;
						if (bgMask[j] || soft[j]) continue;
						int dist = Math.Max(Math.Abs(xx - x), Math.Abs(yy - y));
						if (dist > nearest) continue;
						if (dist < nearest) { nearest = dist; fr = fg = fb = fn = 0; }
						fr += p[j * 4 + 2]; fg += p[j * 4 + 1]; fb += p[j * 4]; fn++;
					}
				if (fn == 0 || nearest > 3) continue;
				double ur = fr / (double)fn - br, ug = fg / (double)fn - bg, ub = fb / (double)fn - bb;
				double uu = ur * ur + ug * ug + ub * ub;
				if (uu < tol * tol) continue;
				double vr = p[i * 4 + 2] - br, vg = p[i * 4 + 1] - bg, vb = p[i * 4] - bb;
				double mix = Math.Max(0.0, Math.Min(1.0, (vr * ur + vg * ug + vb * ub) / uu));
				if (mix * Math.Sqrt(uu) <= noise || mix < 0.04) continue;
				fringeA[i] = (byte)Math.Round(mix * p[i * 4 + 3]);
				fringeC[i * 3] = Unmix(p[i * 4], bb, mix);
				fringeC[i * 3 + 1] = Unmix(p[i * 4 + 1], bg, mix);
				fringeC[i * 3 + 2] = Unmix(p[i * 4 + 2], br, mix);
			}

		for (int i = 0; i < n; i++)
		{
			if (bgMask[i] && fringeA[i] > 0)
			{
				p[i * 4] = fringeC[i * 3];
				p[i * 4 + 1] = fringeC[i * 3 + 1];
				p[i * 4 + 2] = fringeC[i * 3 + 2];
				p[i * 4 + 3] = fringeA[i];
			}
			else if (bgMask[i])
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
	public static Result WithSpace(Result r, int percent, bool keep = false)
	{
		if (percent <= 0 && !keep) return r;
		var o = new Result
		{
			Image = r.Image, SourceW = r.SourceW, SourceH = r.SourceH, ContentW = r.ContentW, ContentH = r.ContentH, Squared = r.Squared,
			Removed = r.Removed, AlreadyClear = r.AlreadyClear, InsideLeft = r.InsideLeft, Round = r.Round, BgR = r.BgR, BgG = r.BgG, BgB = r.BgB,
		};
		if (percent > 0) o.Image = AddSpace(o.Image, percent);
		if (keep) o.Image = KeepSize(o.Image, o);
		return o;
	}

	/// <summary>
	/// A square centred on the biggest shape: for a circle logo, exactly on the circle. Blank space is cropped; the
	/// square is still big enough for every other visible part (a ™ beside the circle), so nothing is cut off.
	/// Works on a transparent background (visible = not see-through) and on a kept plain one (visible = not the
	/// edge colour; any space added is filled with that colour).
	/// </summary>
	private static Img CentreOnMain(Img img, Result r)
	{
		int w = img.W, h = img.H, n = w * h;
		byte[] p = img.Px;

		// what's visible, and what to fill new space with
		var edge = new List<int>();
		for (int x = 0; x < w; x++) { edge.Add(x); edge.Add((h - 1) * w + x); }
		for (int y = 1; y < h - 1; y++) { edge.Add(y * w); edge.Add(y * w + w - 1); }
		bool clear = edge.Count(i => p[i * 4 + 3] < 128) * 2 > edge.Count;
		var visible = new bool[n];
		byte[] fill = { 0, 0, 0, 0 };
		if (clear)
		{
			for (int i = 0; i < n; i++) visible[i] = p[i * 4 + 3] > 8;
		}
		else
		{
			var count = new Dictionary<int, int>();
			foreach (int i in edge)
			{
				int key = p[i * 4] | p[i * 4 + 1] << 8 | p[i * 4 + 2] << 16;
				count.TryGetValue(key, out int c);
				count[key] = c + 1;
			}
			int bgKey = count.OrderByDescending(kv => kv.Value).First().Key;
			fill = new byte[] { (byte)bgKey, (byte)(bgKey >> 8), (byte)(bgKey >> 16), 255 };
			for (int i = 0; i < n; i++)
			{
				int dd = Math.Max(Math.Abs(p[i * 4] - fill[0]), Math.Max(Math.Abs(p[i * 4 + 1] - fill[1]), Math.Abs(p[i * 4 + 2] - fill[2])));
				visible[i] = dd > 32 && p[i * 4 + 3] > 8;
			}
		}

		// the visible parts, with the bounds of each; specks don't count
		var label = new int[n];
		var boxes = new List<int[]> { null }; // x0, y0, x1, y1, size
		var stack = new Stack<int>();
		for (int s = 0; s < n; s++)
		{
			if (!visible[s] || label[s] != 0) continue;
			int id = boxes.Count;
			var b = new[] { w, h, -1, -1, 0 };
			label[s] = id;
			stack.Push(s);
			while (stack.Count > 0)
			{
				int i = stack.Pop(), x = i % w, y = i / w;
				b[4]++;
				if (x < b[0]) b[0] = x;
				if (y < b[1]) b[1] = y;
				if (x > b[2]) b[2] = x;
				if (y > b[3]) b[3] = y;
				for (int dy = -1; dy <= 1; dy++)
					for (int dx = -1; dx <= 1; dx++)
					{
						int xx = x + dx, yy = y + dy;
						if (xx < 0 || yy < 0 || xx >= w || yy >= h) continue;
						int j = yy * w + xx;
						if (visible[j] && label[j] == 0) { label[j] = id; stack.Push(j); }
					}
			}
			boxes.Add(b);
		}
		if (boxes.Count == 1) return img; // nothing visible
		int limit = Math.Max(3, Math.Min(64, boxes.Skip(1).Max(b => b[4]) / 1000));
		var parts = boxes.Skip(1).Where(b => b[4] >= limit).ToList();
		int ax0 = parts.Min(b => b[0]), ay0 = parts.Min(b => b[1]), ax1 = parts.Max(b => b[2]), ay1 = parts.Max(b => b[3]);

		// the centre: the round outline's centre when there is one, else the middle of everything visible
		double cx, cy;
		double[] circle = FitOutline(visible, label, boxes, limit, w, h);
		r.Round = circle != null;
		if (circle != null)
		{
			cx = circle[0]; cy = circle[1];
			r.ContentW = r.ContentH = (int)Math.Round(circle[2] * 2);
		}
		else
		{
			cx = (ax0 + ax1 + 1) / 2.0; cy = (ay0 + ay1 + 1) / 2.0;
			r.ContentW = ax1 - ax0 + 1;
			r.ContentH = ay1 - ay0 + 1;
		}
		double half = Math.Max(Math.Max(cx - ax0, ax1 + 1 - cx), Math.Max(cy - ay0, ay1 + 1 - cy));
		if (circle != null) half = Math.Max(half, circle[2]);
		half += 1; // the faint anti-aliased rim just outside what counted as visible

		int side = (int)Math.Ceiling(half * 2);
		int ox = (int)Math.Round(cx - side / 2.0), oy = (int)Math.Round(cy - side / 2.0);
		var o = new Img(side, side);
		for (int y = 0; y < side; y++)
			for (int x = 0; x < side; x++)
			{
				int sx = ox + x, sy = oy + y, di = (y * side + x) * 4;
				if (sx >= 0 && sy >= 0 && sx < w && sy < h)
					Buffer.BlockCopy(p, (sy * w + sx) * 4, o.Px, di, 4);
				else
					Buffer.BlockCopy(fill, 0, o.Px, di, 4);
			}
		return o;
	}

	/// <summary>
	/// Fits a circle to the logo's outer outline (visible pixels next to the space outside it). Points that don't
	/// fit, such as a ™ or the gaps where stripes cut the circle, are dropped and the fit repeated. Returns
	/// {cx, cy, radius} when most of the outline is round, else null.
	/// </summary>
	private static double[] FitOutline(bool[] visible, int[] label, List<int[]> boxes, int limit, int w, int h)
	{
		int n = w * h;
		// outside: the not-visible space reachable from the picture's edge
		var outside = new bool[n];
		var queue = new Queue<int>();
		for (int i = 0; i < n; i++)
		{
			int x = i % w, y = i / w;
			if ((x == 0 || y == 0 || x == w - 1 || y == h - 1) && !visible[i]) { outside[i] = true; queue.Enqueue(i); }
		}
		while (queue.Count > 0)
		{
			int i = queue.Dequeue(), x = i % w, y = i / w;
			foreach (int j in new[] { x > 0 ? i - 1 : -1, x < w - 1 ? i + 1 : -1, y > 0 ? i - w : -1, y < h - 1 ? i + w : -1 })
				if (j >= 0 && !outside[j] && !visible[j]) { outside[j] = true; queue.Enqueue(j); }
		}
		var pts = new List<double[]>();
		for (int i = 0; i < n; i++)
		{
			if (!visible[i] || boxes[label[i]][4] < limit) continue;
			int x = i % w, y = i / w;
			if ((x > 0 && outside[i - 1]) || (x < w - 1 && outside[i + 1]) || (y > 0 && outside[i - w]) || (y < h - 1 && outside[i + w]))
				pts.Add(new double[] { x + 0.5, y + 0.5 });
		}
		if (pts.Count < 24) return null;

		// RANSAC: circles through 3 random outline points; the best covers the most of its ring (in 72 steps of 5°),
		// weighted by its size, so the logo's outer circle wins over stripe edges, a ™ or the round letters inside
		var rnd = new Random(1);
		double minR = Math.Max(8, Math.Min(w, h) * 0.08);
		double[] best = null;
		double bestScore = 0;
		for (int it = 0; it < 600; it++)
		{
			double[] a = pts[rnd.Next(pts.Count)], b = pts[rnd.Next(pts.Count)], c3 = pts[rnd.Next(pts.Count)];
			double[] c = Through(a, b, c3);
			if (c == null || c[2] < minR || c[2] > Math.Max(w, h)) continue;
			int bins = Coverage(pts, c, out _);
			double score = bins * c[2];
			if (score > bestScore) { bestScore = score; best = c; }
		}
		if (best == null) return null;

		// refine on its points, then judge: round when its points cover at least 60% of the ring
		for (int k = 0; k < 3; k++)
		{
			Coverage(pts, best, out List<double[]> on);
			double[] f = on.Count >= 24 ? FitCircle(on) : null;
			if (f == null) break;
			best = f;
		}
		return Coverage(pts, best, out _) >= 43 ? best : null;
	}

	/// <summary>How many of 72 five-degree steps of the circle have an outline point on it (within 1% or 1.5 px).</summary>
	private static int Coverage(List<double[]> pts, double[] c, out List<double[]> on)
	{
		double tolPx = Math.Max(1.5, c[2] * 0.01);
		var bins = new bool[72];
		on = new List<double[]>();
		foreach (double[] q in pts)
		{
			double dx = q[0] - c[0], dy = q[1] - c[1];
			if (Math.Abs(Math.Sqrt(dx * dx + dy * dy) - c[2]) > tolPx) continue;
			on.Add(q);
			bins[(int)((Math.Atan2(dy, dx) + Math.PI) / (2 * Math.PI) * 72) % 72] = true;
		}
		return bins.Count(x => x);
	}

	/// <summary>The circle through three points, or null when they're (nearly) in a line.</summary>
	private static double[] Through(double[] a, double[] b, double[] c)
	{
		double d = 2 * (a[0] * (b[1] - c[1]) + b[0] * (c[1] - a[1]) + c[0] * (a[1] - b[1]));
		if (Math.Abs(d) < 1e-6) return null;
		double a2 = a[0] * a[0] + a[1] * a[1], b2 = b[0] * b[0] + b[1] * b[1], c2 = c[0] * c[0] + c[1] * c[1];
		double ux = (a2 * (b[1] - c[1]) + b2 * (c[1] - a[1]) + c2 * (a[1] - b[1])) / d;
		double uy = (a2 * (c[0] - b[0]) + b2 * (a[0] - c[0]) + c2 * (b[0] - a[0])) / d;
		return new[] { ux, uy, Math.Sqrt((a[0] - ux) * (a[0] - ux) + (a[1] - uy) * (a[1] - uy)) };
	}

	/// <summary>Least-squares circle through points (Kåsa): x² + y² + Dx + Ey + F = 0.</summary>
	private static double[] FitCircle(List<double[]> pts)
	{
		double sx = 0, sy = 0, sxx = 0, syy = 0, sxy = 0, sz = 0, sxz = 0, syz = 0;
		int m = pts.Count;
		foreach (double[] q in pts)
		{
			double x = q[0], y = q[1], z = x * x + y * y;
			sx += x; sy += y; sxx += x * x; syy += y * y; sxy += x * y; sz += z; sxz += x * z; syz += y * z;
		}
		// [sxx sxy sx][D]   [-sxz]
		// [sxy syy sy][E] = [-syz]
		// [sx  sy  m ][F]   [-sz ]
		double[,] a = { { sxx, sxy, sx, -sxz }, { sxy, syy, sy, -syz }, { sx, sy, m, -sz } };
		for (int col = 0; col < 3; col++)
		{
			int piv = col;
			for (int row = col + 1; row < 3; row++) if (Math.Abs(a[row, col]) > Math.Abs(a[piv, col])) piv = row;
			if (Math.Abs(a[piv, col]) < 1e-9) return null;
			for (int k = 0; k < 4; k++) { double t = a[col, k]; a[col, k] = a[piv, k]; a[piv, k] = t; }
			for (int row = 0; row < 3; row++)
			{
				if (row == col) continue;
				double f = a[row, col] / a[col, col];
				for (int k = col; k < 4; k++) a[row, k] -= f * a[col, k];
			}
		}
		double D = a[0, 3] / a[0, 0], E = a[1, 3] / a[1, 1], F = a[2, 3] / a[2, 2];
		double cx = -D / 2, cy = -E / 2, rr = cx * cx + cy * cy - F;
		return rr > 1 ? new[] { cx, cy, Math.Sqrt(rr) } : null;
	}

	/// <summary>A square transparent canvas the size of the longer side, with the picture centred (not scaled).</summary>
	private static Img MakeSquare(Img img)
	{
		int s = Math.Max(img.W, img.H);
		return Pad(img, s, s);
	}

	/// <summary>A bigger transparent canvas with the picture centred on it at its own size (not scaled).</summary>
	private static Img AddSpace(Img img, int percent)
	{
		return Pad(img, (int)Math.Round(img.W * (1 + percent / 100.0)), (int)Math.Round(img.H * (1 + percent / 100.0)));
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
