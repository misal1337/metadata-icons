using System;
using System.IO;
using Microsoft.Win32;

internal static class Wizard
{
	public const string VerbKey = "SOFTWARE\\Classes\\DeviceDisplayObject\\AllItems\\Shell\\Microsoft.DeviceMetadataWizard";

	public const string SavedValue = "MetadataWizardFixOriginalCommand";

	public const string ExeName = "DeviceMetadataWizard.exe";

	public static RegistryKey Hklm()
	{
		return RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64);
	}

	public static string ReadCommand()
	{
		using RegistryKey registryKey = Hklm().OpenSubKey("SOFTWARE\\Classes\\DeviceDisplayObject\\AllItems\\Shell\\Microsoft.DeviceMetadataWizard\\Command");
		return (registryKey == null) ? null : (registryKey.GetValue("") as string);
	}

	public static string ExeFromCommand(string cmd)
	{
		if (string.IsNullOrEmpty(cmd))
		{
			return null;
		}
		cmd = cmd.Trim();
		if (cmd.StartsWith("\""))
		{
			int num = cmd.IndexOf('"', 1);
			if (num <= 1)
			{
				return null;
			}
			return cmd.Substring(1, num - 1);
		}
		int num2 = cmd.IndexOf(".exe", StringComparison.OrdinalIgnoreCase);
		if (num2 <= 0)
		{
			return null;
		}
		return cmd.Substring(0, num2 + 4);
	}

	private static string DirIfWizard(string exe)
	{
		try
		{
			if (exe == null)
			{
				return null;
			}
			string directoryName = Path.GetDirectoryName(Environment.ExpandEnvironmentVariables(exe));
			return File.Exists(Path.Combine(directoryName, "DeviceMetadataWizard.exe")) ? directoryName : null;
		}
		catch (Exception)
		{
			return null;
		}
	}

	public static string FindDir()
	{
		string text = DirIfWizard(ExeFromCommand(ReadCommand()));
		if (text != null)
		{
			return text;
		}
		using (RegistryKey registryKey = Hklm().OpenSubKey("SOFTWARE\\Classes\\DeviceDisplayObject\\AllItems\\Shell\\Microsoft.DeviceMetadataWizard"))
		{
			if (registryKey != null)
			{
				text = DirIfWizard(ExeFromCommand(registryKey.GetValue("MetadataWizardFixOriginalCommand") as string));
				if (text != null)
				{
					return text;
				}
			}
		}
		RegistryView[] array = new RegistryView[2]
		{
			RegistryView.Registry64,
			RegistryView.Registry32
		};
		foreach (RegistryView view in array)
		{
			using RegistryKey registryKey2 = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, view).OpenSubKey("SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Uninstall");
			if (registryKey2 == null)
			{
				continue;
			}
			string[] subKeyNames = registryKey2.GetSubKeyNames();
			foreach (string name in subKeyNames)
			{
				using RegistryKey registryKey3 = registryKey2.OpenSubKey(name);
				string text2 = ((registryKey3 == null) ? null : (registryKey3.GetValue("DisplayName") as string));
				if (text2 != null && text2.IndexOf("Metadata Authoring Wizard", StringComparison.OrdinalIgnoreCase) >= 0)
				{
					string text3 = registryKey3.GetValue("InstallLocation") as string;
					if (!string.IsNullOrEmpty(text3) && File.Exists(Path.Combine(text3, "DeviceMetadataWizard.exe")))
					{
						return text3.TrimEnd('\\');
					}
				}
			}
		}
		string path = "Microsoft Corporation\\Microsoft Devices and Printers Metadata Authoring Wizard";
		string[] array2 = new string[2]
		{
			Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),
			Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles)
		};
		foreach (string text4 in array2)
		{
			if (!string.IsNullOrEmpty(text4))
			{
				string text5 = Path.Combine(text4, path);
				if (File.Exists(Path.Combine(text5, "DeviceMetadataWizard.exe")))
				{
					return text5;
				}
			}
		}
		return null;
	}
}
