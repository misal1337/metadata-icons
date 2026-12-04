// The one window: two pages, Icon maker and Wizard fix, under a header with the update and window
// background buttons.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Shapes;
using Microsoft.Win32;

internal class MainWindow : Window
{
	private readonly FrameworkElement root;
	private readonly SolidColorBrush cardBrush, pageBrush;

	// Header and footer.
	private readonly Button updateBtn, lookBtn, tabIcon, tabPng, tabFix;
	private readonly Ellipse updateDot;
	private readonly Rectangle tabLineIcon, tabLinePng, tabLineFix;
	private readonly FrameworkElement iconPage, pngPage, fixPage;
	private const int PageIcon = 0, PagePng = 1, PageFix = 2;
	private int page;
	private readonly TextBlock note;
	private readonly Popup lookPopup;
	private readonly TextBlock lookMicaTick, lookAcrylicTick;
	private Update.Release newer;
	private bool updating;

	// Icon maker.
	private readonly FrameworkElement emptyPanel, loadedPanel;
	private readonly Image big;
	private readonly Grid small;
	private readonly TextBlock info, iconStatus;
	private readonly Button saveBtn;
	private IconResult result;
	private string sourcePath;

	// .png maker.
	private readonly FrameworkElement pngEmpty, pngLoaded;
	private readonly Image pngBig;
	private readonly TextBlock pngBgInfo, pngInfo, pngStatus;
	private readonly Button pngSaveBtn;
	private readonly CheckBox pngRemove, pngInside, pngTrim, pngSquare, pngCentre, pngKeep, pngUpscale;
	private Img pngSource;
	private Img pngUp;                        // pngSource upscaled 2× by AI, once asked for
	private CancellationTokenSource pngUpRun; // the upscaling under way
	private PngMaker.Result pngResult;
	private string pngPath;
	private readonly TextBlock pngSpaceVal;
	private readonly Button pngSpaceLess, pngSpaceMore;
	private int pngSpace; // %, in steps of SpaceStep, up to 200
	private const int SpaceStep = 2;

	// Wizard fix.
	private readonly TextBlock wizardVal, fixVal, providerVal, fixStatus;
	private readonly Button installBtn, uninstallBtn;

	private const string Icons = "Segoe Fluent Icons, Segoe MDL2 Assets";

	[System.Runtime.InteropServices.DllImport("user32.dll")]
	private static extern int GetWindowLong(IntPtr h, int index);

	[System.Runtime.InteropServices.DllImport("user32.dll")]
	private static extern int SetWindowLong(IntPtr h, int index, int value);

	public MainWindow(string initialPicture, bool updated, bool openFix = false, bool openPng = false)
	{
		Title = "Metadata icons";
		Width = 720;
		SizeToContent = SizeToContent.Height;
		ResizeMode = ResizeMode.CanMinimize;
		WindowStartupLocation = WindowStartupLocation.CenterScreen;
		AllowDrop = true;
		Theme.Setup(this);
		string dialogBg = Theme.Dark ? "#FF2C2C2C" : "#FFF9F9F9";
		string popupStroke = Theme.Dark ? "#33000000" : "#0F000000";
		string xaml = @"
<Grid xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml'
      xmlns:shell='clr-namespace:System.Windows.Shell;assembly=PresentationFramework'
      Background='{DynamicResource PageBrush}' TextElement.FontFamily='Segoe UI Variable Text, Segoe UI' TextElement.FontSize='14' TextElement.Foreground='" + Theme.Text + @"'>
  <Grid.Resources>" + Theme.Resources() + @"</Grid.Resources>
  <Grid.RowDefinitions><RowDefinition Height='32'/><RowDefinition Height='Auto'/></Grid.RowDefinitions>

  <Grid Grid.Row='0'>
    <Image x:Name='TitleIcon' Width='16' Height='16' Margin='16,0,0,0' HorizontalAlignment='Left' VerticalAlignment='Center' RenderOptions.BitmapScalingMode='HighQuality'/>
    <TextBlock x:Name='TitleText' Text='Metadata icons' FontSize='12' Margin='44,0,0,1' VerticalAlignment='Center'/>
    <StackPanel Orientation='Horizontal' HorizontalAlignment='Right' VerticalAlignment='Top'>
      <Button x:Name='MinBtn' Style='{StaticResource CaptionMin}' Width='46' Height='32' shell:WindowChrome.IsHitTestVisibleInChrome='True'>
        <TextBlock Text='&#xE921;' FontFamily='" + Icons + @"' FontSize='10'/>
      </Button>
      <Button x:Name='CloseBtn' Style='{StaticResource CaptionClose}' Width='46' Height='32' shell:WindowChrome.IsHitTestVisibleInChrome='True'>
        <TextBlock Text='&#xE8BB;' FontFamily='" + Icons + @"' FontSize='10'/>
      </Button>
    </StackPanel>
  </Grid>

<Grid Grid.Row='1' Margin='24,8,24,16'>
  <Grid.RowDefinitions>
    <RowDefinition Height='Auto'/><RowDefinition Height='Auto'/><RowDefinition Height='Auto'/><RowDefinition Height='Auto'/>
  </Grid.RowDefinitions>

  <Grid Grid.Row='0'>
    <Grid.ColumnDefinitions><ColumnDefinition Width='*'/><ColumnDefinition Width='Auto'/><ColumnDefinition Width='Auto'/></Grid.ColumnDefinitions>
    <TextBlock Text='Metadata icons' FontFamily='Segoe UI Variable Display, Segoe UI' FontSize='20' FontWeight='SemiBold' VerticalAlignment='Center'/>
    <Grid Grid.Column='1' Margin='0,0,4,0'>
      <Button x:Name='UpdateBtn' Style='{StaticResource Icon}' Width='32' ToolTip='Check for updates'>
        <TextBlock Text='&#xE896;' FontFamily='" + Icons + @"' FontSize='16'/>
      </Button>
      <Ellipse x:Name='UpdateDot' Width='6' Height='6' Fill='" + Theme.AccentHex + @"' HorizontalAlignment='Right' VerticalAlignment='Top' Margin='0,5,5,0' IsHitTestVisible='False' Visibility='Collapsed'/>
    </Grid>
    <Button x:Name='LookBtn' Grid.Column='2' Style='{StaticResource Icon}' Width='32' ToolTip='Window background'>
      <TextBlock Text='&#xE790;' FontFamily='" + Icons + @"' FontSize='16'/>
    </Button>
    <Popup x:Name='LookPopup' Grid.Column='2' Placement='Bottom' AllowsTransparency='True' StaysOpen='False' PopupAnimation='Fade' VerticalOffset='4' HorizontalOffset='-128'>
      <Border Background='" + dialogBg + @"' BorderBrush='" + popupStroke + @"' BorderThickness='1' CornerRadius='8' Padding='4' Width='160' Margin='0,0,0,8'>
        <StackPanel>
          <Button x:Name='LookMica' Style='{StaticResource Tab}' HorizontalContentAlignment='Stretch' Height='34'>
            <Grid Width='136'><TextBlock x:Name='LookMicaTick' Text='&#xE73E;' FontFamily='" + Icons + @"' FontSize='12' VerticalAlignment='Center'/><TextBlock Text='Mica' Margin='26,0,0,0' Foreground='" + Theme.Text + @"'/></Grid>
          </Button>
          <Button x:Name='LookAcrylic' Style='{StaticResource Tab}' HorizontalContentAlignment='Stretch' Height='34'>
            <Grid Width='136'><TextBlock x:Name='LookAcrylicTick' Text='&#xE73E;' FontFamily='" + Icons + @"' FontSize='12' VerticalAlignment='Center'/><TextBlock Text='Acrylic' Margin='26,0,0,0' Foreground='" + Theme.Text + @"'/></Grid>
          </Button>
        </StackPanel>
      </Border>
    </Popup>
  </Grid>

  <StackPanel Grid.Row='1' Orientation='Horizontal' Margin='-12,10,0,12'>
    <Grid>
      <Button x:Name='TabIcon' Style='{StaticResource Tab}' Content='Icon maker' Height='36'/>
      <Rectangle x:Name='TabLineIcon' Height='3' Width='16' RadiusX='1.5' RadiusY='1.5' Fill='" + Theme.AccentHex + @"' VerticalAlignment='Bottom' IsHitTestVisible='False'/>
    </Grid>
    <Grid>
      <Button x:Name='TabPng' Style='{StaticResource Tab}' Content='.png maker' Height='36'/>
      <Rectangle x:Name='TabLinePng' Height='3' Width='16' RadiusX='1.5' RadiusY='1.5' Fill='" + Theme.AccentHex + @"' VerticalAlignment='Bottom' IsHitTestVisible='False'/>
    </Grid>
    <Grid>
      <Button x:Name='TabFix' Style='{StaticResource Tab}' Content='Wizard fix' Height='36'/>
      <Rectangle x:Name='TabLineFix' Height='3' Width='16' RadiusX='1.5' RadiusY='1.5' Fill='" + Theme.AccentHex + @"' VerticalAlignment='Bottom' IsHitTestVisible='False'/>
    </Grid>
  </StackPanel>

  <Grid Grid.Row='2'>
    <Grid x:Name='IconPage'>
      <Grid.RowDefinitions><RowDefinition Height='Auto'/><RowDefinition Height='Auto'/><RowDefinition Height='*'/><RowDefinition Height='Auto'/></Grid.RowDefinitions>
      <TextBlock Grid.Row='0' Margin='0,0,0,16' TextWrapping='Wrap' Foreground='" + Theme.Text2 + @"'
        Text='Turns a PNG, ICO or WebP picture into an icon the Metadata Authoring Wizard accepts: 256, 48, 32, 24 and 16 pixels in full colour, 256 colours and 16 colours. A 512-pixel image is added when the picture is at least 512 pixels.'/>
      <Border Grid.Row='1' CornerRadius='8' Background='{DynamicResource CardBrush}' BorderBrush='" + Theme.CardStroke + @"' BorderThickness='1' Padding='16' Height='322'>
        <Grid>
          <StackPanel x:Name='Empty' VerticalAlignment='Center' HorizontalAlignment='Center'>
            <TextBlock Text='Drop a PNG, ICO or WebP here' FontSize='16' HorizontalAlignment='Center'/>
            <TextBlock Text='or choose Open' Foreground='" + Theme.Text2 + @"' Margin='0,4,0,0' HorizontalAlignment='Center'/>
          </StackPanel>
          <Grid x:Name='Loaded' Visibility='Collapsed'>
            <Grid.ColumnDefinitions><ColumnDefinition Width='256'/><ColumnDefinition Width='*'/></Grid.ColumnDefinitions>
            <Grid.RowDefinitions><RowDefinition Height='*'/><RowDefinition Height='Auto'/></Grid.RowDefinitions>
            <Image x:Name='Big' Width='256' Height='256' VerticalAlignment='Center' HorizontalAlignment='Center' RenderOptions.BitmapScalingMode='HighQuality'/>
            <Grid x:Name='Small' Grid.Column='1' Margin='24,0,0,0' VerticalAlignment='Center' HorizontalAlignment='Right'/>
            <TextBlock x:Name='Info' Grid.Row='1' Grid.ColumnSpan='2' Margin='0,12,0,0' Foreground='" + Theme.Text2 + @"' TextTrimming='CharacterEllipsis'/>
          </Grid>
        </Grid>
      </Border>
      <TextBlock Grid.Row='2' x:Name='IconStatus' Margin='0,16,0,0' TextWrapping='Wrap' Foreground='" + Theme.Text2 + @"'/>
      <StackPanel Grid.Row='3' Orientation='Horizontal' HorizontalAlignment='Right' Margin='0,16,0,0'>
        <Button x:Name='OpenBtn' Style='{StaticResource Std}' Content='Open…' Margin='0,0,8,0'/>
        <Button x:Name='SaveBtn' Style='{StaticResource Accent}' Content='Save icon…' IsEnabled='False'/>
      </StackPanel>
    </Grid>

    <Grid x:Name='PngPage' Visibility='Hidden'>
      <Grid.RowDefinitions><RowDefinition Height='Auto'/><RowDefinition Height='Auto'/><RowDefinition Height='*'/><RowDefinition Height='Auto'/></Grid.RowDefinitions>
      <TextBlock Grid.Row='0' Margin='0,0,0,16' TextWrapping='Wrap' Foreground='" + Theme.Text2 + @"'
        Text='Turns a PNG, ICO, WebP, AVIF, JPG or BMP picture into a PNG. It can remove a plain background, such as the white around a logo, trim the picture to what is left and make it square.'/>
      <Border Grid.Row='1' CornerRadius='8' Background='{DynamicResource CardBrush}' BorderBrush='" + Theme.CardStroke + @"' BorderThickness='1' Padding='16' Height='386'>
        <Grid>
          <StackPanel x:Name='PngEmpty' VerticalAlignment='Center' HorizontalAlignment='Center'>
            <TextBlock Text='Drop a PNG, ICO, WebP, AVIF, JPG or BMP here' FontSize='16' HorizontalAlignment='Center'/>
            <TextBlock Text='or choose Open' Foreground='" + Theme.Text2 + @"' Margin='0,4,0,0' HorizontalAlignment='Center'/>
          </StackPanel>
          <Grid x:Name='PngLoaded' Visibility='Collapsed'>
            <Grid.ColumnDefinitions><ColumnDefinition Width='256'/><ColumnDefinition Width='*'/></Grid.ColumnDefinitions>
            <Grid.RowDefinitions><RowDefinition Height='*'/><RowDefinition Height='Auto'/></Grid.RowDefinitions>
            <Border Width='256' Height='256' CornerRadius='4' VerticalAlignment='Center' ClipToBounds='True'>
              <Border.Background>
                <DrawingBrush TileMode='Tile' Viewport='0,0,16,16' ViewportUnits='Absolute'>
                  <DrawingBrush.Drawing>
                    <DrawingGroup>
                      <GeometryDrawing Brush='" + (Theme.Dark ? "#FF2B2B2B" : "#FFFFFFFF") + @"'><GeometryDrawing.Geometry><RectangleGeometry Rect='0,0,2,2'/></GeometryDrawing.Geometry></GeometryDrawing>
                      <GeometryDrawing Brush='" + (Theme.Dark ? "#FF3A3A3A" : "#FFE6E6E6") + @"'><GeometryDrawing.Geometry><GeometryGroup><RectangleGeometry Rect='0,0,1,1'/><RectangleGeometry Rect='1,1,1,1'/></GeometryGroup></GeometryDrawing.Geometry></GeometryDrawing>
                    </DrawingGroup>
                  </DrawingBrush.Drawing>
                </DrawingBrush>
              </Border.Background>
              <Image x:Name='PngBig' Stretch='Uniform' StretchDirection='DownOnly' Margin='8' RenderOptions.BitmapScalingMode='HighQuality'/>
            </Border>
            <StackPanel Grid.Column='1' Margin='24,0,0,0' VerticalAlignment='Center'>
              <CheckBox x:Name='PngRemove' Style='{StaticResource Check}' Content='Remove the background' IsChecked='True'/>
              <CheckBox x:Name='PngInside' Style='{StaticResource Check}' Content='Also inside shapes (holes in letters)' Margin='28,0,0,0'/>
              <CheckBox x:Name='PngTrim' Style='{StaticResource Check}' Content='Trim to the picture' IsChecked='True'/>
              <CheckBox x:Name='PngSquare' Style='{StaticResource Check}' Content='Make it square (adds transparent space)'/>
              <CheckBox x:Name='PngCentre' Style='{StaticResource Check}' Content='Centre a round logo (crops to a square)'/>
              <CheckBox x:Name='PngKeep' Style='{StaticResource Check}' Content='Keep the original size (logo centred)'/>
              <StackPanel Orientation='Horizontal' Margin='0,4,0,0'>
                <TextBlock Text='Space around' VerticalAlignment='Center' Margin='0,0,12,1'/>
                <Button x:Name='PngSpaceLess' Style='{StaticResource Icon}' Width='32' ToolTip='Less space'>
                  <TextBlock Text='&#xE738;' FontFamily='" + Icons + @"' FontSize='12'/>
                </Button>
                <TextBlock x:Name='PngSpaceVal' Width='56' TextAlignment='Center' VerticalAlignment='Center' Margin='0,0,0,1'/>
                <Button x:Name='PngSpaceMore' Style='{StaticResource Icon}' Width='32' ToolTip='More space'>
                  <TextBlock Text='&#xE710;' FontFamily='" + Icons + @"' FontSize='12'/>
                </Button>
              </StackPanel>
              <CheckBox x:Name='PngUpscale' Style='{StaticResource Check}' Content='AI upscale 2× (smoother edges)' Margin='0,4,0,0'/>
              <TextBlock x:Name='PngBgInfo' Margin='0,12,0,0' TextWrapping='Wrap' Foreground='" + Theme.Text2 + @"'/>
            </StackPanel>
            <TextBlock x:Name='PngInfo' Grid.Row='1' Grid.ColumnSpan='2' Margin='0,12,0,0' Foreground='" + Theme.Text2 + @"' TextTrimming='CharacterEllipsis'/>
          </Grid>
        </Grid>
      </Border>
      <TextBlock Grid.Row='2' x:Name='PngStatus' Margin='0,16,0,0' TextWrapping='Wrap' Foreground='" + Theme.Text2 + @"'/>
      <StackPanel Grid.Row='3' Orientation='Horizontal' HorizontalAlignment='Right' Margin='0,16,0,0'>
        <Button x:Name='PngOpenBtn' Style='{StaticResource Std}' Content='Open…' Margin='0,0,8,0'/>
        <Button x:Name='PngSaveBtn' Style='{StaticResource Accent}' Content='Save PNG…' IsEnabled='False'/>
      </StackPanel>
    </Grid>

    <Grid x:Name='FixPage' Visibility='Hidden'>
      <Grid.RowDefinitions><RowDefinition Height='Auto'/><RowDefinition Height='Auto'/><RowDefinition Height='*'/><RowDefinition Height='Auto'/></Grid.RowDefinitions>
      <TextBlock Grid.Row='0' Margin='0,0,0,16' TextWrapping='Wrap' Foreground='" + Theme.Text2 + @"'
        Text='Makes Create metadata package in Devices and Printers work again on Windows versions that no longer include the Device Display Objects provider. Windows asks for admin rights once when you install or uninstall.'/>
      <Border Grid.Row='1' CornerRadius='8' Background='{DynamicResource CardBrush}' BorderBrush='" + Theme.CardStroke + @"' BorderThickness='1' Padding='16,10,16,10'>
        <Grid>
          <Grid.ColumnDefinitions><ColumnDefinition Width='Auto'/><ColumnDefinition Width='*'/></Grid.ColumnDefinitions>
          <Grid.RowDefinitions><RowDefinition/><RowDefinition/><RowDefinition/></Grid.RowDefinitions>
          <TextBlock Grid.Row='0' Style='{StaticResource Label}' Text='Wizard'/>
          <TextBlock Grid.Row='0' Grid.Column='1' x:Name='WizardVal' Style='{StaticResource Value}'/>
          <TextBlock Grid.Row='1' Style='{StaticResource Label}' Text='Windows provider'/>
          <TextBlock Grid.Row='1' Grid.Column='1' x:Name='ProviderVal' Style='{StaticResource Value}'/>
          <TextBlock Grid.Row='2' Style='{StaticResource Label}' Text='Fix'/>
          <TextBlock Grid.Row='2' Grid.Column='1' x:Name='FixVal' Style='{StaticResource Value}'/>
        </Grid>
      </Border>
      <TextBlock Grid.Row='2' x:Name='FixStatus' Margin='0,16,0,0' TextWrapping='Wrap' Foreground='" + Theme.Text2 + @"'/>
      <StackPanel Grid.Row='3' Orientation='Horizontal' HorizontalAlignment='Right' Margin='0,16,0,0'>
        <Button x:Name='UninstallBtn' Style='{StaticResource Std}' Content='Uninstall' Margin='0,0,8,0'/>
        <Button x:Name='InstallBtn' Style='{StaticResource Accent}' Content='Install'/>
      </StackPanel>
    </Grid>
  </Grid>

  <Grid Grid.Row='3' Margin='-24,16,-24,0'>
    <Rectangle Height='1' Fill='" + Theme.Divider + @"' VerticalAlignment='Top'/>
    <Grid Margin='24,12,24,0'>
      <TextBlock x:Name='Note' FontSize='12' Foreground='" + Theme.Text2 + @"' TextTrimming='CharacterEllipsis' Margin='0,0,60,0'/>
      <TextBlock Text='v" + Update.Version + @"' FontSize='12' Foreground='" + Theme.Text3 + @"' HorizontalAlignment='Right'/>
    </Grid>
  </Grid>
</Grid>
</Grid>";
		root = (FrameworkElement)XamlReader.Parse(xaml);
		cardBrush = new SolidColorBrush(Theme.CardFor(Theme.Backdrop));
		pageBrush = new SolidColorBrush(Theme.PageFor(Theme.Backdrop));
		root.Resources["CardBrush"] = cardBrush;
		root.Resources["PageBrush"] = pageBrush;
		Content = root;
		T Find<T>(string name) where T : class => (T)root.FindName(name);

		// The title bar is the app's own, as in Uniwake, so the backdrop's tint covers it too.
		System.Windows.Shell.WindowChrome.SetWindowChrome(this, new System.Windows.Shell.WindowChrome
		{
			CaptionHeight = 32,
			GlassFrameThickness = new Thickness(-1),
			ResizeBorderThickness = new Thickness(0),
			CornerRadius = new CornerRadius(0),
			UseAeroCaptionButtons = false,
		});
		SourceInitialized += (s, e) => // without WS_SYSMENU, DWM doesn't draw its own buttons behind ours
		{
			IntPtr h = new System.Windows.Interop.WindowInteropHelper(this).Handle;
			SetWindowLong(h, -16, GetWindowLong(h, -16) & ~0x00080000);
		};
		Find<Button>("MinBtn").Click += (s, e) => WindowState = WindowState.Minimized;
		Find<Button>("CloseBtn").Click += (s, e) => Close();
		var titleText = Find<TextBlock>("TitleText");
		Activated += (s, e) => titleText.Opacity = 1;
		Deactivated += (s, e) => titleText.Opacity = 0.55;
		var titleIcon = Find<Image>("TitleIcon");
		Loaded += (s, e) => titleIcon.Source = SmallIcon(VisualTreeHelper.GetDpi(this).DpiScaleX);

		updateBtn = Find<Button>("UpdateBtn");
		updateDot = Find<Ellipse>("UpdateDot");
		lookBtn = Find<Button>("LookBtn");
		lookPopup = Find<Popup>("LookPopup");
		lookMicaTick = Find<TextBlock>("LookMicaTick");
		lookAcrylicTick = Find<TextBlock>("LookAcrylicTick");
		tabIcon = Find<Button>("TabIcon");
		tabPng = Find<Button>("TabPng");
		tabFix = Find<Button>("TabFix");
		tabLineIcon = Find<Rectangle>("TabLineIcon");
		tabLinePng = Find<Rectangle>("TabLinePng");
		tabLineFix = Find<Rectangle>("TabLineFix");
		iconPage = Find<FrameworkElement>("IconPage");
		pngPage = Find<FrameworkElement>("PngPage");
		fixPage = Find<FrameworkElement>("FixPage");

		pngEmpty = Find<FrameworkElement>("PngEmpty");
		pngLoaded = Find<FrameworkElement>("PngLoaded");
		pngBig = Find<Image>("PngBig");
		pngBgInfo = Find<TextBlock>("PngBgInfo");
		pngInfo = Find<TextBlock>("PngInfo");
		pngStatus = Find<TextBlock>("PngStatus");
		pngSaveBtn = Find<Button>("PngSaveBtn");
		pngRemove = Find<CheckBox>("PngRemove");
		pngInside = Find<CheckBox>("PngInside");
		pngTrim = Find<CheckBox>("PngTrim");
		pngSquare = Find<CheckBox>("PngSquare");
		pngCentre = Find<CheckBox>("PngCentre");
		pngKeep = Find<CheckBox>("PngKeep");
		pngUpscale = Find<CheckBox>("PngUpscale");
		pngSpaceVal = Find<TextBlock>("PngSpaceVal");
		pngSpaceLess = Find<Button>("PngSpaceLess");
		pngSpaceMore = Find<Button>("PngSpaceMore");
		note = Find<TextBlock>("Note");

		emptyPanel = Find<FrameworkElement>("Empty");
		loadedPanel = Find<FrameworkElement>("Loaded");
		big = Find<Image>("Big");
		small = Find<Grid>("Small");
		info = Find<TextBlock>("Info");
		iconStatus = Find<TextBlock>("IconStatus");
		saveBtn = Find<Button>("SaveBtn");

		wizardVal = Find<TextBlock>("WizardVal");
		fixVal = Find<TextBlock>("FixVal");
		providerVal = Find<TextBlock>("ProviderVal");
		fixStatus = Find<TextBlock>("FixStatus");
		installBtn = Find<Button>("InstallBtn");
		uninstallBtn = Find<Button>("UninstallBtn");

		tabIcon.Click += (s, e) => ShowPage(PageIcon);
		tabPng.Click += (s, e) => ShowPage(PagePng);
		tabFix.Click += (s, e) => ShowPage(PageFix);
		Find<Button>("PngOpenBtn").Click += (s, e) => PngOpen();
		pngSaveBtn.Click += (s, e) => PngSave();
		HoldToRepeat(pngSpaceLess, -SpaceStep);
		HoldToRepeat(pngSpaceMore, SpaceStep);
		SetSpace(0);
		foreach (CheckBox cb in new[] { pngRemove, pngInside, pngTrim, pngSquare, pngCentre, pngUpscale })
		{
			cb.Checked += (s, e) => { PngEnable(); PngRedo(); };
			cb.Unchecked += (s, e) => { PngEnable(); PngRedo(); };
		}
		pngKeep.Checked += (s, e) => PngShow();
		pngKeep.Unchecked += (s, e) => PngShow();
		lookBtn.Click += (s, e) => { ShowLookTicks(); lookPopup.PlacementTarget = lookBtn; lookPopup.IsOpen = true; };
		Find<Button>("LookMica").Click += (s, e) => PickBackdrop(Theme.Mica);
		Find<Button>("LookAcrylic").Click += (s, e) => PickBackdrop(Theme.Acrylic);
		updateBtn.Click += (s, e) => UpdateClicked();
		Find<Button>("OpenBtn").Click += (s, e) => Open();
		saveBtn.Click += (s, e) => Save();
		installBtn.Click += (s, e) => RunFix("install");
		uninstallBtn.Click += (s, e) => RunFix("uninstall");
		DragOver += (s, e) =>
		{
			e.Effects = e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None;
			e.Handled = true;
		};
		Drop += (s, e) =>
		{
			if (e.Data.GetData(DataFormats.FileDrop) is string[] files && files.Length > 0)
			{
				if (page == PagePng) PngLoad(files[0]);
				else
				{
					ShowPage(PageIcon);
					LoadFile(files[0]);
				}
			}
		};

		ShowPage(openFix ? PageFix : openPng ? PagePng : PageIcon);
		SetStatus(iconStatus, null);
		SetStatus(pngStatus, null);
		RefreshFix();
		if (updated) SetNote("Updated to v" + Update.Version);
		Loaded += async (s, e) =>
		{
			if (initialPicture != null) { if (openPng) PngLoad(initialPicture); else LoadFile(initialPicture); }
			await Task.Delay(4000); // one quiet check for a newer release, soon after starting
			await CheckUpdate(true);
		};
	}

	private static void SetStatus(TextBlock t, string text)
	{
		t.Text = text ?? "";
		t.Visibility = string.IsNullOrEmpty(text) ? Visibility.Collapsed : Visibility.Visible;
	}

	private void SetNote(string text) => note.Text = text ?? "";

	private void ShowPage(int which)
	{
		page = which;
		// Hidden, not collapsed: the window keeps one size whichever page shows.
		var on = (Brush)new BrushConverter().ConvertFromString(Theme.Text);
		var off = (Brush)new BrushConverter().ConvertFromString(Theme.Text2);
		var pages = new[] { iconPage, pngPage, fixPage };
		var tabs = new[] { tabIcon, tabPng, tabFix };
		var lines = new[] { tabLineIcon, tabLinePng, tabLineFix };
		for (int i = 0; i < 3; i++)
		{
			bool shown = i == which;
			pages[i].Visibility = shown ? Visibility.Visible : Visibility.Hidden;
			tabs[i].Foreground = shown ? on : off;
			tabs[i].FontWeight = shown ? FontWeights.SemiBold : FontWeights.Normal;
			lines[i].Visibility = shown ? Visibility.Visible : Visibility.Hidden;
		}
		if (which == PageFix) RefreshFix();
	}

	// ---- .png maker ----

	private void PngOpen()
	{
		var dlg = new OpenFileDialog
		{
			Title = "Choose a picture",
			Filter = "PNG, ICO, WebP, AVIF, JPG or BMP (*.png;*.ico;*.webp;*.avif;*.jpg;*.jpeg;*.bmp)|*.png;*.ico;*.webp;*.avif;*.jpg;*.jpeg;*.bmp|All pictures (*.png;*.ico;*.webp;*.avif;*.jpg;*.jpeg;*.bmp;*.gif;*.tif;*.tiff)|*.png;*.ico;*.webp;*.avif;*.jpg;*.jpeg;*.bmp;*.gif;*.tif;*.tiff",
		};
		if (dlg.ShowDialog(this) == true) PngLoad(dlg.FileName);
	}

	private void PngLoad(string path)
	{
		try
		{
			pngSource = PngMaker.LoadLargest(path);
			pngPath = path;
			pngUp = null;
			pngUpRun?.Cancel();
		}
		catch (Exception ex)
		{
			SetStatus(pngStatus, ReadError(path, ex));
			return;
		}
		pngEmpty.Visibility = Visibility.Collapsed;
		pngLoaded.Visibility = Visibility.Visible;
		pngSaveBtn.IsEnabled = true;
		PngRedo();
	}

	private void SetSpace(int percent)
	{
		pngSpace = Math.Max(0, Math.Min(200, percent));
		pngSpaceVal.Text = pngSpace == 0 ? "None" : "+" + pngSpace + "%";
		pngSpaceLess.IsEnabled = pngSpace > 0;
		pngSpaceMore.IsEnabled = pngSpace < 200;
		PngShow();
	}

	/// <summary>− and +: a click is one step; held down, the value keeps changing (after 0.4 s, every 70 ms).</summary>
	private void HoldToRepeat(Button b, int step)
	{
		var timer = new System.Windows.Threading.DispatcherTimer();
		bool repeated = false;
		timer.Tick += (s, e) =>
		{
			if (!b.IsPressed || !b.IsEnabled) { timer.Stop(); return; }
			timer.Interval = TimeSpan.FromMilliseconds(70);
			repeated = true;
			SetSpace(pngSpace + step);
		};
		b.PreviewMouseLeftButtonDown += (s, e) =>
		{
			repeated = false;
			timer.Interval = TimeSpan.FromMilliseconds(400);
			timer.Start();
		};
		b.Click += (s, e) =>
		{
			timer.Stop();
			if (!repeated) SetSpace(pngSpace + step);
			repeated = false;
		};
		b.LostMouseCapture += (s, e) => timer.Stop();
	}

	private PngMaker.Result pngBase; // the result before space is added

	/// <summary>Why a picture couldn't be read; WebP and AVIF need codecs from the Microsoft Store.</summary>
	private static string ReadError(string path, Exception ex)
	{
		string ext = System.IO.Path.GetExtension(path).ToLowerInvariant();
		if (ex is NotSupportedException || ex is FileFormatException)
		{
			if (ext == ".webp")
				return "Windows can't open WebP pictures on this PC. Install Webp Image Extensions from the Microsoft Store, then try again.";
			if (ext == ".avif")
				return "Windows can't open AVIF pictures on this PC. Install AV1 Video Extension from the Microsoft Store, then try again.";
		}
		return "Couldn't read " + System.IO.Path.GetFileName(path) + ": " + ex.Message;
	}

	private void PngEnable()
	{
		pngInside.IsEnabled = pngRemove.IsChecked == true;
		// centring crops and squares by itself
		pngTrim.IsEnabled = pngSquare.IsEnabled = pngCentre.IsChecked != true;
	}

	private void PngRedo()
	{
		if (pngSource == null) return;
		Img src = pngSource;
		if (pngUpscale.IsChecked == true)
		{
			if (pngUp == null) { PngUpscale(); return; } // comes back here when done
			src = pngUp;
		}
		else pngUpRun?.Cancel();
		var o = new PngMaker.Options { Remove = pngRemove.IsChecked == true, Inside = pngInside.IsChecked == true, Trim = pngTrim.IsChecked == true, Square = pngSquare.IsChecked == true, Centre = pngCentre.IsChecked == true };
		// background removal on the upscaled picture: its soft edges are worked out at the finer size
		pngBase = PngMaker.Make(src, o);
		PngShow();
	}

	/// <summary>Upscales the picture 2× by AI in the background (a few seconds), showing progress, then redoes the PNG.</summary>
	private async void PngUpscale()
	{
		if (pngUpRun != null) return;
		Img source = pngSource;
		if (Math.Max(source.W, source.H) > Upscaler.MaxSide)
		{
			pngUpscale.IsChecked = false;
			SetStatus(pngStatus, "The picture is already " + source.W + " × " + source.H + ", so it isn't upscaled (up to " + Upscaler.MaxSide + " px).");
			return;
		}
		var run = new CancellationTokenSource();
		pngUpRun = run;
		pngSaveBtn.IsEnabled = false;
		SetStatus(pngStatus, "AI upscaling… 0%");
		int shown = 0;
		var watch = System.Diagnostics.Stopwatch.StartNew();
		Img big = null;
		string error = null;
		try
		{
			big = await Task.Run(() => Upscaler.Up2(source, f =>
			{
				int pc = (int)(f * 100);
				if (pc == shown) return;
				shown = pc;
				Dispatcher.BeginInvoke(new Action(() => { if (pngUpRun == run && !run.IsCancellationRequested) SetStatus(pngStatus, "AI upscaling… " + pc + "%"); }));
			}, run.Token));
		}
		catch (OperationCanceledException) { }
		catch (Exception ex) { error = "Couldn't upscale: " + ex.Message; }
		pngUpRun = null;
		run.Dispose();
		pngSaveBtn.IsEnabled = pngSource != null;
		if (source != pngSource) { if (pngUpscale.IsChecked == true) PngRedo(); return; } // another picture came meanwhile
		if (error != null)
		{
			pngUpscale.IsChecked = false;
			SetStatus(pngStatus, error);
			return;
		}
		if (big == null) { SetStatus(pngStatus, null); return; } // unticked meanwhile
		pngUp = big;
		PngRedo();
		SetStatus(pngStatus, "Upscaled 2× by AI in " + watch.Elapsed.TotalSeconds.ToString("0.0") + " s.");
	}

	private void PngShow()
	{
		if (pngBase == null) return;
		bool remove = pngRemove.IsChecked == true;
		pngResult = PngMaker.WithSpace(pngBase, pngSpace, pngKeep.IsChecked == true);
		// shown pixel for pixel, made smaller only when it doesn't fit
		double unit = 1.0 / VisualTreeHelper.GetDpi(this).DpiScaleX;
		BitmapSourceAt(pngResult.Image, unit);
		bool up = pngResult.SourceW != pngSource.W;
		pngInfo.Text = System.IO.Path.GetFileName(pngPath) + " · " + pngSource.W + " × " + pngSource.H
			+ (up ? " → AI 2× " + pngResult.SourceW + " × " + pngResult.SourceH : "")
			+ " → PNG " + pngResult.Image.W + " × " + pngResult.Image.H
			+ (pngResult.Image.W != pngResult.ContentW || pngResult.Image.H != pngResult.ContentH
				? ", picture " + pngResult.ContentW + " × " + pngResult.ContentH + " centred" : "");
		if (!remove) pngBgInfo.Text = "";
		else if (pngResult.AlreadyClear) pngBgInfo.Text = "The picture's edge is already transparent, so there's no background to remove.";
		else if (!pngResult.Removed) pngBgInfo.Text = "No plain background was found along the picture's edge.";
		else
		{
			string hex = string.Format("#{0:X2}{1:X2}{2:X2}", pngResult.BgR, pngResult.BgG, pngResult.BgB);
			string name = BgName(pngResult.BgR, pngResult.BgG, pngResult.BgB);
			pngBgInfo.Text = "Removed the " + (name != "" ? name + " background (" + hex + ")." : "background colour " + hex + ".");
			// enclosed areas of that colour (the inside of an "o") stay unless asked; say so when there are some
			if (pngInside.IsChecked != true && pngResult.InsideLeft > 16 && pngResult.InsideLeft * 2000L > (long)pngResult.SourceW * pngResult.SourceH)
				pngBgInfo.Text += " Some areas inside the shapes have that colour too: tick Also inside shapes to clear them.";
		}
		if (pngCentre.IsChecked == true)
			pngBgInfo.Text = (pngBgInfo.Text + (pngResult.Round
				? " Centred on the round outline (" + pngResult.ContentW + " px across)."
				: " No round outline found, so it's centred on the whole logo.")).Trim();
		SetStatus(pngStatus, null);
	}

	private void BitmapSourceAt(Img img, double unit)
	{
		var bmp = img.ToBitmap();
		pngBig.Source = bmp;
		pngBig.MaxWidth = img.W * unit;
		pngBig.MaxHeight = img.H * unit;
		pngBig.StretchDirection = StretchDirection.Both;
	}

	private static string BgName(byte r, byte g, byte b)
	{
		int max = Math.Max(r, Math.Max(g, b)), min = Math.Min(r, Math.Min(g, b));
		if (max - min < 24) return max > 230 ? "white" : max < 30 ? "black" : "grey";
		return "";
	}

	private void PngSave()
	{
		if (pngResult == null) return;
		bool fromPng = System.IO.Path.GetExtension(pngPath).Equals(".png", StringComparison.OrdinalIgnoreCase);
		var dlg = new SaveFileDialog { Title = "Save PNG", Filter = "PNG picture (*.png)|*.png", DefaultExt = ".png" };
		dlg.FileName = System.IO.Path.GetFileNameWithoutExtension(pngPath) + (fromPng ? " (no background)" : "") + ".png";
		try { dlg.InitialDirectory = System.IO.Path.GetDirectoryName(pngPath); } catch (Exception) { }
		if (dlg.ShowDialog(this) != true) return;
		try
		{
			PngMaker.Save(pngResult.Image, dlg.FileName);
		}
		catch (Exception ex)
		{
			SetStatus(pngStatus, "Couldn't save: " + ex.Message);
			return;
		}
		SetStatus(pngStatus, "Saved " + System.IO.Path.GetFileName(dlg.FileName) + " (" + pngResult.Image.W + " × " + pngResult.Image.H + ").");
	}

	// ---- Window background ----

	private void ShowLookTicks()
	{
		bool mica = Theme.Backdrop == Theme.Mica;
		lookMicaTick.Visibility = mica ? Visibility.Visible : Visibility.Hidden;
		lookAcrylicTick.Visibility = mica ? Visibility.Hidden : Visibility.Visible;
	}

	private void PickBackdrop(string backdrop)
	{
		lookPopup.IsOpen = false;
		Theme.Backdrop = backdrop;
		Theme.ApplyBackdrop(this, backdrop);
		cardBrush.Color = Theme.CardFor(backdrop);
		pageBrush.Color = Theme.PageFor(backdrop);
	}

	/// <summary>The app icon's frame for a 16-dip image at this scale, from the icon embedded in the exe.</summary>
	private static ImageSource SmallIcon(double scale)
	{
		try
		{
			using (Stream s = typeof(MainWindow).Assembly.GetManifestResourceStream("app.ico"))
			{
				var dec = new System.Windows.Media.Imaging.IconBitmapDecoder(s, System.Windows.Media.Imaging.BitmapCreateOptions.None, System.Windows.Media.Imaging.BitmapCacheOption.OnLoad);
				int want = (int)Math.Round(16 * scale);
				var frames = dec.Frames.OrderBy(f => f.PixelWidth).ToList();
				return frames.FirstOrDefault(f => f.PixelWidth >= want && f.Format.BitsPerPixel == 32)
					?? frames.FirstOrDefault(f => f.PixelWidth >= want) ?? frames.Last();
			}
		}
		catch (Exception)
		{
			return null;
		}
	}

	// ---- Updates ----

	private async Task CheckUpdate(bool quiet)
	{
		updateBtn.IsEnabled = false;
		if (!quiet) SetNote("Checking for updates…");
		Update.Release rel = null;
		string error = null;
		await Task.Run(() =>
		{
			try { rel = Update.Latest(); }
			catch (Exception ex) { error = ex.Message; }
		});
		updateBtn.IsEnabled = true;
		if (rel != null && Update.Newer(rel.Tag, Update.Version) && !string.IsNullOrEmpty(rel.Url))
		{
			newer = rel;
			updateDot.Visibility = Visibility.Visible;
			updateBtn.ToolTip = "Update to v" + rel.Tag;
			SetNote("Version " + rel.Tag + " is out: click the download button at the top to update.");
		}
		else if (!quiet)
		{
			SetNote(error != null ? "Couldn't check for updates: " + error : "Metadata icons is up to date (v" + Update.Version + ").");
		}
	}

	private async void UpdateClicked()
	{
		if (updating) return;
		if (newer == null)
		{
			await CheckUpdate(false);
			return;
		}
		updating = true;
		updateBtn.IsEnabled = false;
		SetNote("Downloading version " + newer.Tag + "…");
		string err = null;
		Update.Release rel = newer;
		await Task.Run(() => err = Update.Install(rel));
		updating = false;
		updateBtn.IsEnabled = true;
		if (err == null)
		{
			Close(); // the new copy is starting
			return;
		}
		if (err == "folder") // a folder this user can't write to: get it from the release page instead
		{
			SetNote("Can't write to this app's folder: opening the release page.");
			try { System.Diagnostics.Process.Start(rel.Page); } catch (Exception) { }
			return;
		}
		SetNote("Couldn't update: " + err);
	}

	// ---- Icon maker ----

	private void Open()
	{
		var dlg = new OpenFileDialog
		{
			Title = "Choose a picture",
			Filter = "PNG, ICO or WebP (*.png;*.ico;*.webp)|*.png;*.ico;*.webp|All pictures (*.png;*.ico;*.webp;*.avif;*.bmp;*.jpg;*.jpeg;*.gif;*.tif;*.tiff)|*.png;*.ico;*.webp;*.avif;*.bmp;*.jpg;*.jpeg;*.gif;*.tif;*.tiff",
		};
		if (dlg.ShowDialog(this) == true) LoadFile(dlg.FileName);
	}

	private void LoadFile(string path)
	{
		try
		{
			result = IconBuilder.Build(IconBuilder.Load(path));
			sourcePath = path;
		}
		catch (Exception ex)
		{
			SetStatus(iconStatus, ReadError(path, ex));

			return;
		}
		ShowPreview();
		saveBtn.IsEnabled = true;
		var notes = new List<string>();
		if (Math.Max(result.SourceW, result.SourceH) < 256)
			notes.Add("The picture is smaller than 256 pixels, so it was enlarged. A bigger picture gives a sharper icon.");
		if (result.SourceW != result.SourceH)
			notes.Add("The picture isn't square, so it was centred on a transparent square.");
		if (result.CornerFixed)
			notes.Add("One corner pixel was made transparent because the wizard requires a transparent corner.");
		SetStatus(iconStatus, string.Join(" ", notes));
	}

	private void ShowPreview()
	{
		emptyPanel.Visibility = Visibility.Collapsed;
		loadedPanel.Visibility = Visibility.Visible;
		// Images are shown pixel for pixel, whatever the display scaling.
		double unit = 1.0 / VisualTreeHelper.GetDpi(this).DpiScaleX;
		big.Source = result.Entries.First(e => e.Size == 256 && e.Bpp == 32).Preview.ToBitmap();
		big.Width = big.Height = 256 * unit;
		small.Children.Clear();
		small.RowDefinitions.Clear();
		small.ColumnDefinitions.Clear();
		int[] sizes = { 48, 32, 24, 16 };
		small.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
		foreach (int _ in sizes) small.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(60) });
		for (int i = 0; i < 4; i++) small.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
		var ink2 = (Brush)new BrushConverter().ConvertFromString(Theme.Text2);
		var ink3 = (Brush)new BrushConverter().ConvertFromString(Theme.Text3);
		for (int c = 0; c < sizes.Length; c++)
			Put(new TextBlock { Text = sizes[c].ToString(), Foreground = ink3, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 0, 0, 8) }, 0, c + 1);
		string[] names = { "Full colour", "256 colours", "16 colours" };
		int[] depths = { 32, 8, 4 };
		for (int r = 0; r < 3; r++)
		{
			Put(new TextBlock { Text = names[r], Foreground = ink2, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 20, 0) }, r + 1, 0);
			for (int c = 0; c < sizes.Length; c++)
			{
				IconEntry entry = result.Entries.First(x => x.Size == sizes[c] && x.Bpp == depths[r]);
				var img = new Image { Source = entry.Preview.ToBitmap(), Width = entry.Size * unit, Height = entry.Size * unit, Stretch = Stretch.Fill,
					HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
				RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.NearestNeighbor);
				var cell = new Grid { Height = 64 };
				cell.Children.Add(img);
				Put(cell, r + 1, c + 1);
			}
		}
		info.Text = System.IO.Path.GetFileName(sourcePath) + "  ·  " + result.SourceW + " × " + result.SourceH + "  ·  " + result.Entries.Count + " images"
			+ (result.Has512 ? ", largest 512 × 512" : ", largest 256 × 256");
	}

	private void Put(UIElement el, int row, int col)
	{
		Grid.SetRow(el, row);
		Grid.SetColumn(el, col);
		small.Children.Add(el);
	}

	private void Save()
	{
		var dlg = new SaveFileDialog { Title = "Save icon", Filter = "Icon (*.ico)|*.ico", DefaultExt = ".ico" };
		bool fromIco = System.IO.Path.GetExtension(sourcePath).Equals(".ico", StringComparison.OrdinalIgnoreCase);
		dlg.FileName = System.IO.Path.GetFileNameWithoutExtension(sourcePath) + (fromIco ? " (wizard)" : "") + ".ico";
		try { dlg.InitialDirectory = System.IO.Path.GetDirectoryName(sourcePath); } catch (Exception) { }
		if (dlg.ShowDialog(this) != true) return;
		try
		{
			IconBuilder.Save(result, dlg.FileName);
		}
		catch (Exception ex)
		{
			SetStatus(iconStatus, "Couldn't save: " + ex.Message);
			return;
		}
		string check = IconBuilder.CheckWithWizard(dlg.FileName);
		string saved = "Saved " + System.IO.Path.GetFileName(dlg.FileName) + ".";
		if (check == null) SetStatus(iconStatus, saved);
		else if (check == "") SetStatus(iconStatus, saved + " The wizard's own icon check accepts it.");
		else SetStatus(iconStatus, saved + " The wizard's icon check reports: " + check);
	}

	// ---- Wizard fix ----

	private void RefreshFix()
	{
		Fix.State st = Fix.Read();
		wizardVal.Text = st.WizardDir != null ? "Installed" : "Not installed";
		wizardVal.ToolTip = st.WizardDir;
		providerVal.Text = st.ProviderPresent ? "Present, so the wizard works without the fix" : "Missing, so this PC needs the fix";
		fixVal.Text = st.Installed ? "Installed" : st.Partly ? "Partly installed" : "Not installed";
		installBtn.Content = st.Installed || st.Partly ? "Reinstall" : "Install";
		installBtn.IsEnabled = st.WizardDir != null;
		uninstallBtn.IsEnabled = st.CommandIsOurs || st.LauncherPresent;
		if (st.WizardDir == null && string.IsNullOrEmpty(fixStatus.Text))
			fixStatus.Text = "Install the Devices and Printers Metadata Authoring Wizard first, then come back here.";
		SetStatus(fixStatus, fixStatus.Text);
	}

	private async void RunFix(string action)
	{
		installBtn.IsEnabled = uninstallBtn.IsEnabled = false;
		SetStatus(fixStatus, action == "install" ? "Installing…" : "Removing…");
		string msg = null;
		bool elevated = Program.IsAdmin();
		await Task.Run(() =>
		{
			if (elevated) Program.Do(action, out msg);
			else Program.RunElevated(action, out msg);
		});
		if (!elevated) Theme.Raise(this);
		SetStatus(fixStatus, msg);
		RefreshFix();
	}
}
