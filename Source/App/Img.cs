using System.Windows.Media;
using System.Windows.Media.Imaging;

internal class Img
{
	public int W;

	public int H;

	public byte[] Px;

	public Img(int w, int h)
	{
		W = w;
		H = h;
		Px = new byte[w * h * 4];
	}

	public BitmapSource ToBitmap()
	{
		BitmapSource bitmapSource = BitmapSource.Create(W, H, 96.0, 96.0, PixelFormats.Bgra32, null, Px, W * 4);
		bitmapSource.Freeze();
		return bitmapSource;
	}
}
