// Windows 11 look for WPF: light or dark from Windows, the accent colour, WinUI 3's colours, and a Mica
// or Acrylic backdrop behind the whole window (Acrylic by default, as in Uniwake).
using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using Microsoft.Win32;

internal static class Theme
{
	private struct MARGINS { public int l, r, t, b; }

	public const string Mica = "mica";
	public const string Acrylic = "acrylic";
	private const string SettingsKey = @"Software\Metadata.icons";

	public static readonly bool Dark = !LightTheme();
	public static readonly Color Accent = AccentColor(Dark);

	public static string Text => Dark ? "#FFFFFFFF" : "#E4000000";
	public static string Text2 => Dark ? "#C5FFFFFF" : "#9E000000";
	public static string Text3 => Dark ? "#87FFFFFF" : "#72000000";
	public static string CardStroke => Dark ? "#19000000" : "#0F000000";
	public static string Divider => Dark ? "#15FFFFFF" : "#14000000";
	public static string AccentHex => Hex(Accent);

	/// <summary>The tint over the whole window, title bar included: Uniwake's on Acrylic, none on Mica.</summary>
	public static Color PageFor(string backdrop)
	{
		if (backdrop != Acrylic) return Colors.Transparent;
		return Dark ? Color.FromArgb(0x61, 0, 0, 0) : Color.FromArgb(0x85, 255, 255, 255); // 38% black, 52% white
	}

	/// <summary>The card fill for a backdrop: Uniwake's on Acrylic, WinUI's on Mica.</summary>
	public static Color CardFor(string backdrop)
	{
		if (Dark) return backdrop == Acrylic ? Color.FromArgb(0x12, 255, 255, 255) : Color.FromArgb(0x0D, 255, 255, 255);
		return Color.FromArgb(0xB3, 255, 255, 255);
	}

	[DllImport("dwmapi.dll")]
	private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);

	[DllImport("dwmapi.dll")]
	private static extern int DwmExtendFrameIntoClientArea(IntPtr hwnd, ref MARGINS m);

	private static bool LightTheme()
	{
		using (RegistryKey k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize"))
		{
			object v = k?.GetValue("AppsUseLightTheme");
			return v is int i && i != 0;
		}
	}

	private static Color AccentColor(bool dark)
	{
		using (RegistryKey k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Explorer\Accent"))
		{
			if (k?.GetValue("AccentPalette") is byte[] p && p.Length >= 32)
			{
				int i = dark ? 1 : 4; // Light 2 in dark mode, Dark 1 in light mode
				return Color.FromRgb(p[i * 4], p[i * 4 + 1], p[i * 4 + 2]);
			}
		}
		return dark ? Color.FromRgb(153, 235, 255) : Color.FromRgb(0, 95, 184);
	}

	public static string Hex(Color c) => $"#{c.A:X2}{c.R:X2}{c.G:X2}{c.B:X2}";

	/// <summary>The saved window background: Acrylic unless the user chose Mica.</summary>
	public static string Backdrop
	{
		get
		{
			try
			{
				using (RegistryKey k = Registry.CurrentUser.OpenSubKey(SettingsKey))
					return (k?.GetValue("Backdrop") as string) == Mica ? Mica : Acrylic;
			}
			catch (Exception) { return Acrylic; }
		}
		set
		{
			try
			{
				using (RegistryKey k = Registry.CurrentUser.CreateSubKey(SettingsKey))
					k.SetValue("Backdrop", value == Mica ? Mica : Acrylic);
			}
			catch (Exception) { }
		}
	}

	public static void Setup(Window w)
	{
		w.UseLayoutRounding = true;
		w.Background = new SolidColorBrush(Dark ? Color.FromRgb(32, 32, 32) : Color.FromRgb(243, 243, 243));
		TextOptions.SetTextFormattingMode(w, TextFormattingMode.Ideal);
		// A smooth start: without this the window showed a grey placeholder, then a solid dark window during
		// DWM's open animation, and only then switched to the backdrop. Now it stays cloaked (composed but
		// not shown) until WPF has drawn its first frame over the backdrop, and appears without the animation.
		w.SourceInitialized += (s, e) =>
		{
			IntPtr h = new WindowInteropHelper(w).Handle;
			int on = 1;
			DwmSetWindowAttribute(h, 3, ref on, 4);  // DWMWA_TRANSITIONS_FORCEDISABLED
			DwmSetWindowAttribute(h, 13, ref on, 4); // DWMWA_CLOAK
			ApplyBackdrop(w, Backdrop);
		};
		w.ContentRendered += async (s, e) =>
		{
			await System.Threading.Tasks.Task.Delay(50); // the first frame reaches DWM
			IntPtr h = new WindowInteropHelper(w).Handle;
			int off = 0;
			DwmSetWindowAttribute(h, 13, ref off, 4);
		};
	}

	/// <summary>Puts Mica or Acrylic behind the whole window (Windows 11 22H2 and later).</summary>
	public static void ApplyBackdrop(Window w, string backdrop)
	{
		IntPtr h = new WindowInteropHelper(w).Handle;
		if (h == IntPtr.Zero) return;
		int dark = Dark ? 1 : 0;
		DwmSetWindowAttribute(h, 20, ref dark, 4);
		int type = backdrop == Mica ? 2 : 3; // DWMSBT_MAINWINDOW (Mica), DWMSBT_TRANSIENTWINDOW (Acrylic)
		if (Environment.OSVersion.Version.Build >= 22621 && DwmSetWindowAttribute(h, 38, ref type, 4) == 0)
		{
			var m = new MARGINS { l = -1, r = -1, t = -1, b = -1 };
			DwmExtendFrameIntoClientArea(h, ref m);
			HwndSource.FromHwnd(h).CompositionTarget.BackgroundColor = Colors.Transparent;
			w.Background = Brushes.Transparent;
		}
	}

	public static void Raise(Window w)
	{
		w.Activate();
		if (!w.IsActive)
		{
			w.WindowState = WindowState.Minimized;
			w.WindowState = WindowState.Normal;
			w.Activate();
		}
	}

	/// <summary>Button styles: Std (standard), Accent, and Icon (a small subtle button, filled only on hover).</summary>
	public static string Resources()
	{
		string ctl = Dark ? "#0FFFFFFF" : "#B3FFFFFF";
		string stroke = Dark ? "#18FFFFFF" : "#29000000";
		string disBg = Dark ? "#0BFFFFFF" : "#4DF9F9F9";
		string disFg = Dark ? "#5DFFFFFF" : "#5C000000";
		string hover = Dark ? "#0FFFFFFF" : "#0A000000";
		string onAccent = Dark ? "#FF000000" : "#FFFFFFFF";
		string accDisBg = Dark ? "#28FFFFFF" : "#37000000";
		string accDisFg = Dark ? "#87FFFFFF" : "#FFFFFFFF";
		string template = @"
<Style x:Key='{KEY}' TargetType='Button'>
  <Setter Property='Foreground' Value='{FG}'/>
  <Setter Property='Background' Value='{BG}'/>
  <Setter Property='BorderBrush' Value='{BR}'/>
  <Setter Property='MinWidth' Value='{MINW}'/>
  <Setter Property='Height' Value='32'/>
  <Setter Property='FocusVisualStyle' Value='{StaticResource FocusRing}'/>
  <Setter Property='Template'>
    <Setter.Value>
      <ControlTemplate TargetType='Button'>
        <Grid>
          <Border x:Name='Base' CornerRadius='4' Background='{TemplateBinding Background}' BorderBrush='{TemplateBinding BorderBrush}' BorderThickness='{BT}' SnapsToDevicePixels='True'/>
          <Border x:Name='Hover' CornerRadius='4' Background='{HOVER}' Opacity='0'/>
          <ContentPresenter x:Name='Text' Margin='{PAD}' HorizontalAlignment='Center' VerticalAlignment='Center'/>
        </Grid>
        <ControlTemplate.Triggers>
          <Trigger Property='IsMouseOver' Value='True'>
            <Trigger.EnterActions><BeginStoryboard><Storyboard><DoubleAnimation Storyboard.TargetName='Hover' Storyboard.TargetProperty='Opacity' To='1' Duration='0:0:0.083'/></Storyboard></BeginStoryboard></Trigger.EnterActions>
            <Trigger.ExitActions><BeginStoryboard><Storyboard><DoubleAnimation Storyboard.TargetName='Hover' Storyboard.TargetProperty='Opacity' To='0' Duration='0:0:0.083'/></Storyboard></BeginStoryboard></Trigger.ExitActions>
          </Trigger>
          <Trigger Property='IsPressed' Value='True'>
            <Setter TargetName='Hover' Property='Background' Value='{PRESSED}'/>
            <Setter TargetName='Text' Property='Opacity' Value='0.79'/>
          </Trigger>
          <Trigger Property='IsEnabled' Value='False'>
            <Setter TargetName='Base' Property='Background' Value='{DBG}'/>
            <Setter TargetName='Base' Property='BorderBrush' Value='{DBR}'/>
            <Setter Property='Foreground' Value='{DFG}'/>
          </Trigger>
        </ControlTemplate.Triggers>
      </ControlTemplate>
    </Setter.Value>
  </Setter>
</Style>";
		string std = template.Replace("{KEY}", "Std").Replace("{FG}", Text).Replace("{BG}", ctl).Replace("{BR}", stroke)
			.Replace("{HOVER}", hover).Replace("{PRESSED}", Dark ? "#06FFFFFF" : "#05000000")
			.Replace("{DBG}", disBg).Replace("{DBR}", stroke).Replace("{DFG}", disFg).Replace("{TEXT}", Text)
			.Replace("{MINW}", "120").Replace("{BT}", "1").Replace("{PAD}", "11,0,11,1");
		string accent = template.Replace("{KEY}", "Accent").Replace("{FG}", onAccent).Replace("{BG}", AccentHex).Replace("{BR}", "#14FFFFFF")
			.Replace("{HOVER}", Dark ? "#1A000000" : "#1AFFFFFF").Replace("{PRESSED}", Dark ? "#33000000" : "#33FFFFFF")
			.Replace("{DBG}", accDisBg).Replace("{DBR}", "#00000000").Replace("{DFG}", accDisFg).Replace("{TEXT}", Text)
			.Replace("{MINW}", "120").Replace("{BT}", "1").Replace("{PAD}", "11,0,11,1");
		string icon = template.Replace("{KEY}", "Icon").Replace("{FG}", Text).Replace("{BG}", "#00000000").Replace("{BR}", "#00000000")
			.Replace("{HOVER}", Dark ? "#0FFFFFFF" : "#09000000").Replace("{PRESSED}", Dark ? "#0AFFFFFF" : "#06000000")
			.Replace("{DBG}", "#00000000").Replace("{DBR}", "#00000000").Replace("{DFG}", disFg).Replace("{TEXT}", Text)
			.Replace("{MINW}", "32").Replace("{BT}", "0").Replace("{PAD}", "0");
		string tab = template.Replace("{KEY}", "Tab").Replace("{FG}", Text2).Replace("{BG}", "#00000000").Replace("{BR}", "#00000000")
			.Replace("{HOVER}", Dark ? "#0FFFFFFF" : "#09000000").Replace("{PRESSED}", Dark ? "#0AFFFFFF" : "#06000000")
			.Replace("{DBG}", "#00000000").Replace("{DBR}", "#00000000").Replace("{DFG}", disFg).Replace("{TEXT}", Text)
			.Replace("{MINW}", "0").Replace("{BT}", "0").Replace("{PAD}", "12,0,12,1");
		string text = "<Style x:Key='Label' TargetType='TextBlock'><Setter Property='Foreground' Value='" + Text2 + "'/><Setter Property='Margin' Value='0,4,24,4'/></Style>"
			+ "<Style x:Key='Value' TargetType='TextBlock'><Setter Property='Foreground' Value='" + Text + "'/><Setter Property='Margin' Value='0,4,0,4'/><Setter Property='TextTrimming' Value='CharacterEllipsis'/></Style>";
		string caption = template.Replace("{FG}", Text).Replace("{BG}", "#00000000").Replace("{BR}", "#00000000")
			.Replace("{DBG}", "#00000000").Replace("{DBR}", "#00000000").Replace("{DFG}", disFg).Replace("{TEXT}", Text)
			.Replace("{MINW}", "46").Replace("{BT}", "0").Replace("{PAD}", "0").Replace("CornerRadius='4'", "CornerRadius='0'");
		string capMin = caption.Replace("{KEY}", "CaptionMin").Replace("{HOVER}", Dark ? "#0FFFFFFF" : "#09000000").Replace("{PRESSED}", Dark ? "#0AFFFFFF" : "#06000000");
		string capClose = caption.Replace("{KEY}", "CaptionClose").Replace("{HOVER}", "#FFC42B1C").Replace("{PRESSED}", "#E6C42B1C")
			.Replace("<Setter TargetName='Text' Property='Opacity' Value='0.79'/>", "<Setter Property='Foreground' Value='#FFFFFFFF'/>")
			.Replace("</ControlTemplate.Triggers>", "<Trigger Property='IsMouseOver' Value='True'><Setter Property='Foreground' Value='#FFFFFFFF'/></Trigger></ControlTemplate.Triggers>");
		// The focus ring: WPF shows a FocusVisualStyle for keyboard focus only, not after a click.
		string ring = "<Style x:Key='FocusRing'><Setter Property='Control.Template'><Setter.Value><ControlTemplate><Border CornerRadius='7' Margin='-3' BorderThickness='2' BorderBrush='" + Text + "' SnapsToDevicePixels='True'/></ControlTemplate></Setter.Value></Setter></Style>";
		// Check box, as in Windows 11: a 20 px rounded box, filled with the accent colour and a tick when on.
		string check = @"
<Style x:Key='Check' TargetType='CheckBox'>
  <Setter Property='Foreground' Value='" + Text + @"'/>
  <Setter Property='HorizontalAlignment' Value='Left'/>
  <Setter Property='FocusVisualStyle' Value='{StaticResource FocusRing}'/>
  <Setter Property='Template'>
    <Setter.Value>
      <ControlTemplate TargetType='CheckBox'>
        <Grid Background='#00000000' MinHeight='32'>
          <Grid.ColumnDefinitions><ColumnDefinition Width='20'/><ColumnDefinition Width='*'/></Grid.ColumnDefinitions>
          <Border x:Name='Box' Width='20' Height='20' CornerRadius='4' BorderThickness='1' VerticalAlignment='Center' SnapsToDevicePixels='True'
                  Background='" + (Dark ? "#19000000" : "#06000000") + @"' BorderBrush='" + (Dark ? "#8BFFFFFF" : "#72000000") + @"'/>
          <TextBlock x:Name='Tick' Text='&#xE73E;' FontFamily='Segoe Fluent Icons, Segoe MDL2 Assets' FontSize='12' Foreground='" + onAccent + @"'
                     HorizontalAlignment='Center' VerticalAlignment='Center' Visibility='Hidden'/>
          <ContentPresenter Grid.Column='1' Margin='8,0,0,1' VerticalAlignment='Center'/>
        </Grid>
        <ControlTemplate.Triggers>
          <Trigger Property='IsMouseOver' Value='True'>
            <Setter TargetName='Box' Property='Background' Value='" + (Dark ? "#0FFFFFFF" : "#0A000000") + @"'/>
          </Trigger>
          <Trigger Property='IsChecked' Value='True'>
            <Setter TargetName='Box' Property='Background' Value='" + AccentHex + @"'/>
            <Setter TargetName='Box' Property='BorderBrush' Value='" + AccentHex + @"'/>
            <Setter TargetName='Tick' Property='Visibility' Value='Visible'/>
          </Trigger>
          <Trigger Property='IsEnabled' Value='False'>
            <Setter Property='Opacity' Value='0.45'/>
          </Trigger>
        </ControlTemplate.Triggers>
      </ControlTemplate>
    </Setter.Value>
  </Setter>
</Style>";
		return ring + std + accent + icon + tab + capMin + capClose + text + check;
	}
}
