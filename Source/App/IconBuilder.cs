using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows.Media;
using System.Windows.Media.Imaging;

internal static class IconBuilder
{
	private static readonly int[] SmallSizes = new int[4] { 48, 32, 24, 16 };

	public static List<Img> Load(string path)
	{
		List<Img> list = new List<Img>();
		using (FileStream bitmapStream = File.OpenRead(path))
		{
			BitmapDecoder bitmapDecoder = BitmapDecoder.Create(bitmapStream, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
			foreach (BitmapFrame frame in bitmapDecoder.Frames)
			{
				FormatConvertedBitmap formatConvertedBitmap = new FormatConvertedBitmap(frame, PixelFormats.Bgra32, null, 0.0);
				Img img = new Img(formatConvertedBitmap.PixelWidth, formatConvertedBitmap.PixelHeight);
				formatConvertedBitmap.CopyPixels(img.Px, img.W * 4, 0);
				list.Add(img);
			}
		}
		if (list.Count == 0)
		{
			throw new InvalidDataException("The file has no images.");
		}
		return list;
	}

	public static IconResult Build(List<Img> frames)
	{
		Img best = frames.OrderByDescending((Img f) => (long)f.W * (long)f.H).First();
		IconResult iconResult = new IconResult();
		iconResult.SourceW = best.W;
		iconResult.SourceH = best.H;
		IconResult iconResult2 = iconResult;
		List<int> list = new List<int>();
		if (Math.Max(best.W, best.H) >= 512)
		{
			list.Add(512);
		}
		list.Add(256);
		list.AddRange(SmallSizes);
		Dictionary<int, Img> dictionary = new Dictionary<int, Img>();
		foreach (int s in list)
		{
			Func<Img, bool> predicate = (Img f) => f.W == s && f.H == s && f != best && HasAlpha(f);
			Img img = frames.FirstOrDefault(predicate);
			Img img2;
			if (img != null)
			{
				img2 = Copy(img);
			}
			else
			{
				img2 = ((best.W == s && best.H == s) ? Copy(best) : Resize(best, s));
			}
			if (FixCorner(img2))
			{
				iconResult2.CornerFixed = true;
			}
			dictionary[s] = img2;
			iconResult2.Entries.Add(new IconEntry
			{
				Size = s,
				Bpp = 32,
				Preview = img2,
				Data = ((s >= 256) ? Png(img2) : Dib32(img2))
			});
		}
		int[] smallSizes = SmallSizes;
		foreach (int num2 in smallSizes)
		{
			int[] array = new int[2] { 8, 4 };
			foreach (int bpp in array)
			{
				byte[] data = DibIndexed(dictionary[num2], bpp, out var preview);
				iconResult2.Entries.Add(new IconEntry
				{
					Size = num2,
					Bpp = bpp,
					Preview = preview,
					Data = data
				});
			}
		}
		return iconResult2;
	}

	private static bool HasAlpha(Img f)
	{
		for (int i = 3; i < f.Px.Length; i += 4)
		{
			if (f.Px[i] != byte.MaxValue)
			{
				return true;
			}
		}
		return false;
	}

	private static Img Copy(Img f)
	{
		Img img = new Img(f.W, f.H);
		Buffer.BlockCopy(f.Px, 0, img.Px, 0, f.Px.Length);
		return img;
	}

	private static Img Resize(Img src, int size)
	{
		using Bitmap image = ToGdi(src);
		using Bitmap bitmap = new Bitmap(size, size, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
		using Graphics graphics = Graphics.FromImage(bitmap);
		using ImageAttributes imageAttributes = new ImageAttributes();
		graphics.Clear(System.Drawing.Color.Transparent);
		graphics.CompositingMode = CompositingMode.SourceCopy;
		graphics.CompositingQuality = CompositingQuality.HighQuality;
		graphics.InterpolationMode = InterpolationMode.HighQualityBicubic;
		graphics.PixelOffsetMode = PixelOffsetMode.HighQuality;
		graphics.SmoothingMode = SmoothingMode.HighQuality;
		imageAttributes.SetWrapMode(WrapMode.TileFlipXY);
		double num = (double)size / (double)Math.Max(src.W, src.H);
		int num2 = Math.Max(1, (int)Math.Round((double)src.W * num));
		int num3 = Math.Max(1, (int)Math.Round((double)src.H * num));
		Rectangle destRect = new Rectangle((size - num2) / 2, (size - num3) / 2, num2, num3);
		graphics.DrawImage(image, destRect, 0, 0, src.W, src.H, GraphicsUnit.Pixel, imageAttributes);
		return FromGdi(bitmap);
	}

	private static Bitmap ToGdi(Img img)
	{
		Bitmap bitmap = new Bitmap(img.W, img.H, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
		BitmapData bitmapData = bitmap.LockBits(new Rectangle(0, 0, img.W, img.H), ImageLockMode.WriteOnly, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
		for (int i = 0; i < img.H; i++)
		{
			Marshal.Copy(img.Px, i * img.W * 4, bitmapData.Scan0 + i * bitmapData.Stride, img.W * 4);
		}
		bitmap.UnlockBits(bitmapData);
		return bitmap;
	}

	private static Img FromGdi(Bitmap b)
	{
		Img img = new Img(b.Width, b.Height);
		BitmapData bitmapData = b.LockBits(new Rectangle(0, 0, b.Width, b.Height), ImageLockMode.ReadOnly, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
		for (int i = 0; i < img.H; i++)
		{
			Marshal.Copy(bitmapData.Scan0 + i * bitmapData.Stride, img.Px, i * img.W * 4, img.W * 4);
		}
		b.UnlockBits(bitmapData);
		return img;
	}

	private static bool FixCorner(Img img)
	{
		int num = (img.W * img.H - 1) * 4;
		if (img.Px[3] == 0 || img.Px[num + 3] == 0)
		{
			return false;
		}
		img.Px[0] = (img.Px[1] = (img.Px[2] = (img.Px[3] = 0)));
		return true;
	}

	private static byte[] Png(Img img)
	{
		PngBitmapEncoder pngBitmapEncoder = new PngBitmapEncoder();
		pngBitmapEncoder.Frames.Add(BitmapFrame.Create(img.ToBitmap()));
		using MemoryStream memoryStream = new MemoryStream();
		pngBitmapEncoder.Save(memoryStream);
		return memoryStream.ToArray();
	}

	private static void Header(BinaryWriter w, int size, int bpp, int imageBytes)
	{
		w.Write(40);
		w.Write(size);
		w.Write(size * 2);
		w.Write((short)1);
		w.Write((short)bpp);
		w.Write(0);
		w.Write(imageBytes);
		w.Write(0);
		w.Write(0);
		w.Write(0);
		w.Write(0);
	}

	private static byte[] AndMask(int size, Func<int, int, bool> transparent)
	{
		int num = (size + 31) / 32 * 4;
		byte[] array = new byte[num * size];
		for (int i = 0; i < size; i++)
		{
			for (int j = 0; j < size; j++)
			{
				if (transparent(j, i))
				{
					array[(size - 1 - i) * num + j / 8] |= (byte)(128 >> j % 8);
				}
			}
		}
		return array;
	}

	private static byte[] Dib32(Img img)
	{
		int n = img.W;
		byte[] array = AndMask(n, (int x, int y) => img.Px[(y * n + x) * 4 + 3] == 0);
		using MemoryStream memoryStream = new MemoryStream();
		using BinaryWriter binaryWriter = new BinaryWriter(memoryStream);
		Header(binaryWriter, n, 32, n * n * 4 + array.Length);
		for (int num = n - 1; num >= 0; num--)
		{
			for (int num2 = 0; num2 < n; num2++)
			{
				int num3 = (num * n + num2) * 4;
				if (img.Px[num3 + 3] == 0)
				{
					binaryWriter.Write(0);
					continue;
				}
				binaryWriter.Write(img.Px[num3]);
				binaryWriter.Write(img.Px[num3 + 1]);
				binaryWriter.Write(img.Px[num3 + 2]);
				binaryWriter.Write(img.Px[num3 + 3]);
			}
		}
		binaryWriter.Write(array);
		return memoryStream.ToArray();
	}

	private static byte[] DibIndexed(Img img, int bpp, out Img preview)
	{
		int n = img.W;
		int num = 1 << bpp;
		bool[] opaque = new bool[n * n];
		Dictionary<int, int> dictionary = new Dictionary<int, int>();
		for (int i = 0; i < n * n; i++)
		{
			if (img.Px[i * 4 + 3] >= 128)
			{
				opaque[i] = true;
				int key = (img.Px[i * 4 + 2] << 16) | (img.Px[i * 4 + 1] << 8) | img.Px[i * 4];
				dictionary.TryGetValue(key, out var value);
				dictionary[key] = value + 1;
			}
		}
		List<int> list = MedianCut(dictionary, num - 1);
		list.Insert(0, 0);
		while (list.Count < num)
		{
			list.Add(0);
		}
		Dictionary<int, byte> dictionary2 = new Dictionary<int, byte>();
		byte[] array = new byte[n * n];
		preview = new Img(n, n);
		for (int j = 0; j < n * n; j++)
		{
			if (opaque[j])
			{
				int num2 = (img.Px[j * 4 + 2] << 16) | (img.Px[j * 4 + 1] << 8) | img.Px[j * 4];
				if (!dictionary2.TryGetValue(num2, out var value2))
				{
					value2 = (dictionary2[num2] = Nearest(list, num2));
				}
				array[j] = value2;
				int num3 = list[value2];
				preview.Px[j * 4] = (byte)num3;
				preview.Px[j * 4 + 1] = (byte)(num3 >> 8);
				preview.Px[j * 4 + 2] = (byte)(num3 >> 16);
				preview.Px[j * 4 + 3] = byte.MaxValue;
			}
		}
		byte[] array2 = AndMask(n, (int x, int y) => !opaque[y * n + x]);
		int num4 = (n * bpp + 31) / 32 * 4;
		using MemoryStream memoryStream = new MemoryStream();
		using BinaryWriter binaryWriter = new BinaryWriter(memoryStream);
		Header(binaryWriter, n, bpp, num4 * n + array2.Length);
		foreach (int item in list)
		{
			binaryWriter.Write((byte)item);
			binaryWriter.Write((byte)(item >> 8));
			binaryWriter.Write((byte)(item >> 16));
			binaryWriter.Write((byte)0);
		}
		for (int num5 = n - 1; num5 >= 0; num5--)
		{
			byte[] array3 = new byte[num4];
			for (int num6 = 0; num6 < n; num6++)
			{
				byte b2 = array[num5 * n + num6];
				if (bpp == 8)
				{
					array3[num6] = b2;
				}
				else
				{
					array3[num6 / 2] |= (byte)((num6 % 2 == 0) ? (b2 << 4) : b2);
				}
			}
			binaryWriter.Write(array3);
		}
		binaryWriter.Write(array2);
		return memoryStream.ToArray();
	}

	private static byte Nearest(List<int> pal, int rgb)
	{
		int num = (rgb >> 16) & 0xFF;
		int num2 = (rgb >> 8) & 0xFF;
		int num3 = rgb & 0xFF;
		int num4 = 1;
		int num5 = int.MaxValue;
		for (int i = 1; i < pal.Count; i++)
		{
			int num6 = pal[i];
			int num7 = ((num6 >> 16) & 0xFF) - num;
			int num8 = ((num6 >> 8) & 0xFF) - num2;
			int num9 = (num6 & 0xFF) - num3;
			int num10 = 2 * num7 * num7 + 4 * num8 * num8 + 3 * num9 * num9;
			if (num10 < num5)
			{
				num5 = num10;
				num4 = i;
			}
		}
		return (byte)num4;
	}

	private static List<int> MedianCut(Dictionary<int, int> hist, int max)
	{
		List<int> list = new List<int>();
		if (hist.Count == 0)
		{
			return list;
		}
		if (hist.Count <= max)
		{
			list.AddRange(hist.Keys);
			return list;
		}
		List<List<KeyValuePair<int, int>>> list2 = new List<List<KeyValuePair<int, int>>>();
		list2.Add(hist.ToList());
		List<List<KeyValuePair<int, int>>> list3 = list2;
		while (list3.Count < max)
		{
			int num = -1;
			int pickShift = 0;
			long num2 = 0L;
			for (int i = 0; i < list3.Count; i++)
			{
				if (list3[i].Count >= 2)
				{
					int num3 = WidestChannel(list3[i], out var shift);
					long num4 = num3 * ((IEnumerable<KeyValuePair<int, int>>)list3[i]).Sum((Func<KeyValuePair<int, int>, long>)((KeyValuePair<int, int> e) => e.Value));
					if (num3 > 0 && num4 > num2)
					{
						num2 = num4;
						num = i;
						pickShift = shift;
					}
				}
			}
			if (num < 0)
			{
				break;
			}
			List<KeyValuePair<int, int>> list4 = list3[num].OrderBy((KeyValuePair<int, int> e) => (e.Key >> pickShift) & 0xFF).ToList();
			long num5 = ((IEnumerable<KeyValuePair<int, int>>)list4).Sum((Func<KeyValuePair<int, int>, long>)((KeyValuePair<int, int> e) => e.Value));
			long num6 = 0L;
			int num7 = 1;
			for (int num8 = 0; num8 < list4.Count - 1; num8++)
			{
				num6 += list4[num8].Value;
				if (num6 * 2 >= num5)
				{
					num7 = num8 + 1;
					break;
				}
				num7 = num8 + 1;
			}
			list3[num] = list4.GetRange(0, num7);
			list3.Add(list4.GetRange(num7, list4.Count - num7));
		}
		foreach (List<KeyValuePair<int, int>> item in list3)
		{
			long num9 = 0L;
			long num10 = 0L;
			long num11 = 0L;
			long num12 = 0L;
			foreach (KeyValuePair<int, int> item2 in item)
			{
				num9 += (long)((item2.Key >> 16) & 0xFF) * (long)item2.Value;
				num10 += (long)((item2.Key >> 8) & 0xFF) * (long)item2.Value;
				num11 += (long)(item2.Key & 0xFF) * (long)item2.Value;
				num12 += item2.Value;
			}
			list.Add(((int)(num9 / num12) << 16) | ((int)(num10 / num12) << 8) | (int)(num11 / num12));
		}
		return list;
	}

	private static int WidestChannel(List<KeyValuePair<int, int>> box, out int shift)
	{
		int num = -1;
		shift = 0;
		int[] array = new int[3] { 16, 8, 0 };
		foreach (int num2 in array)
		{
			int num3 = 255;
			int num4 = 0;
			foreach (KeyValuePair<int, int> item in box)
			{
				int num5 = (item.Key >> num2) & 0xFF;
				if (num5 < num3)
				{
					num3 = num5;
				}
				if (num5 > num4)
				{
					num4 = num5;
				}
			}
			if (num4 - num3 > num)
			{
				num = num4 - num3;
				shift = num2;
			}
		}
		return num;
	}

	public static void Save(IconResult r, string path)
	{
		using MemoryStream memoryStream = new MemoryStream();
		using BinaryWriter binaryWriter = new BinaryWriter(memoryStream);
		List<IconEntry> entries = r.Entries;
		binaryWriter.Write((short)0);
		binaryWriter.Write((short)1);
		binaryWriter.Write((short)entries.Count);
		int num = 6 + 16 * entries.Count;
		foreach (IconEntry item in entries)
		{
			binaryWriter.Write((byte)((item.Size < 256) ? ((uint)item.Size) : 0u));
			binaryWriter.Write((byte)((item.Size < 256) ? ((uint)item.Size) : 0u));
			binaryWriter.Write((byte)((item.Bpp == 4) ? 16u : 0u));
			binaryWriter.Write((byte)0);
			binaryWriter.Write((short)1);
			binaryWriter.Write((short)item.Bpp);
			binaryWriter.Write(item.Data.Length);
			binaryWriter.Write(num);
			num += item.Data.Length;
		}
		foreach (IconEntry item2 in entries)
		{
			binaryWriter.Write(item2.Data);
		}
		File.WriteAllBytes(path, memoryStream.ToArray());
	}

	public static string CheckWithWizard(string icoPath)
	{
		string text = Wizard.FindDir();
		if (text == null)
		{
			return null;
		}
		try
		{
			Assembly assembly = Assembly.LoadFrom(Path.Combine(text, "DeviceMetadataWizard.exe"));
			Type type = assembly.GetType("DeviceMetadataWizard.IconValidator", throwOnError: true);
			object obj = Activator.CreateInstance(type, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic, null, new object[1] { icoPath }, null);
			if ((bool)type.GetMethod("IsValidIcon", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic).Invoke(obj, null))
			{
				return "";
			}
			string text2 = type.GetProperty("ErrorMsg", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic).GetValue(obj, null) as string;
			return string.IsNullOrEmpty(text2) ? "The wizard rejected the icon." : text2.Trim();
		}
		catch (Exception)
		{
			return null;
		}
	}
}
