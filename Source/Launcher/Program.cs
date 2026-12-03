using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows.Forms;

internal static class Program
{
	private const string ContainerSwitch = "/container";

	[STAThread]
	private static int Main(string[] args)
	{
		string directoryName = Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location);
		if (args.Length >= 1 && !args[0].Equals("/container", StringComparison.OrdinalIgnoreCase) && !args[0].Equals("/selftest", StringComparison.OrdinalIgnoreCase))
		{
			string text = ExtractGuid(string.Join(" ", args));
			ProcessStartInfo processStartInfo = new ProcessStartInfo(Assembly.GetExecutingAssembly().Location);
			processStartInfo.UseShellExecute = false;
			processStartInfo.WorkingDirectory = directoryName;
			processStartInfo.Arguments = ((text != null) ? ("/container " + text) : "");
			Process.Start(processStartInfo);
			return 0;
		}
		bool flag = args.Length >= 2 && args[0].Equals("/selftest", StringComparison.OrdinalIgnoreCase);
		string text2 = ((args.Length >= 2) ? args[1] : null);
		Assembly assembly = Assembly.LoadFrom(Path.Combine(directoryName, "DeviceMetadataWizard.exe"));
		Application.EnableVisualStyles();
		Application.SetCompatibleTextRenderingDefault(defaultValue: false);
		Type type = assembly.GetType("DeviceMetadataWizard.MainForm", throwOnError: true);
		Form form = (Form)Activator.CreateInstance(type, nonPublic: true);
		if (text2 != null)
		{
			Dictionary<string, object> props = DevQuery.ContainerProperties(text2);
			form.Load += (object param0, EventArgs param1) =>
			{
				Fill(form, props);
			};
		}
		if (flag)
		{
			form.Load += (object param0, EventArgs param1) =>
			{
				Report(form);
			};
			form.Shown += (object param0, EventArgs param1) =>
			{
				form.Close();
			};
			form.Opacity = 0.0;
		}
		Application.Run(form);
		return 0;
	}

	private static string ExtractGuid(string s)
	{
		s = Uri.UnescapeDataString(s.Replace("+", "%2B"));
		MatchCollection matchCollection = Regex.Matches(s, "[0-9A-Fa-f]{8}-[0-9A-Fa-f]{4}-[0-9A-Fa-f]{4}-[0-9A-Fa-f]{4}-[0-9A-Fa-f]{12}");
		if (matchCollection.Count <= 0)
		{
			return null;
		}
		return "{" + matchCollection[matchCollection.Count - 1].Value.ToUpperInvariant() + "}";
	}

	private static object Field(object o, string name)
	{
		FieldInfo field = o.GetType().GetField(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
		if (!(field != null))
		{
			return null;
		}
		return field.GetValue(o);
	}

	private static void SetText(Form form, string field, Dictionary<string, object> p, string key)
	{
		if (Field(form, field) is Control control && p.TryGetValue(key, out var value) && value is string)
		{
			control.Text = (string)value;
		}
	}

	private static void Fill(Form form, Dictionary<string, object> p)
	{
		SetText(form, "_tbManufacturer", p, "656a3bb3-ecc0-43fd-8477-4ae0404a96cd,8192");
		SetText(form, "_tbModelName", p, "656a3bb3-ecc0-43fd-8477-4ae0404a96cd,8194");
		SetText(form, "_tbModelNumber", p, "656a3bb3-ecc0-43fd-8477-4ae0404a96cd,8195");
		SetText(form, "_tbDescription1", p, "78c34fc8-104a-4aca-9ea4-524d52996e57,81");
		SetText(form, "_tbDescription2", p, "78c34fc8-104a-4aca-9ea4-524d52996e57,82");
		if (Field(form, "_clbHardwareId") is CheckedListBox checkedListBox && p.TryGetValue("78c34fc8-104a-4aca-9ea4-524d52996e57,80", out var value) && value is string[])
		{
			string[] array = (string[])value;
			foreach (string text in array)
			{
				int num = text.IndexOf("HardwareId", StringComparison.Ordinal);
				if (num != -1)
				{
					string text2 = text.Substring(num + "HardwareId".Length + 1).Replace('#', '\\');
					if (!checkedListBox.Items.Contains(text2))
					{
						checkedListBox.Items.Add(text2);
					}
				}
			}
		}
		if (Field(form, "_clbModelId") is CheckedListBox checkedListBox2 && p.TryGetValue("80d81ea6-7473-4b0c-8216-efc11a2c4c8b,2", out value) && value is Guid guid)
		{
			string text3 = guid.ToString();
			if (!checkedListBox2.Items.Contains(text3))
			{
				checkedListBox2.Items.Add(text3);
			}
		}
		if (!p.TryGetValue("78c34fc8-104a-4aca-9ea4-524d52996e57,97", out value) || !(value is string))
		{
			return;
		}
		FieldInfo field = form.GetType().GetField("_strPrimaryCategory", BindingFlags.Instance | BindingFlags.NonPublic);
		if (field != null)
		{
			field.SetValue(form, value);
		}
		object obj = Field(form, "_categoriesPage");
		if (obj != null)
		{
			MethodInfo method = obj.GetType().GetMethod("SetPrimatyCategory", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
			if (method != null)
			{
				method.Invoke(obj, new object[1] { value });
			}
		}
	}

	private static void Report(Form form)
	{
		StringBuilder stringBuilder = new StringBuilder();
		string[] array = new string[5] { "_tbManufacturer", "_tbModelName", "_tbModelNumber", "_tbDescription1", "_tbDescription2" };
		foreach (string text in array)
		{
			Control control = Field(form, text) as Control;
			stringBuilder.AppendLine(text + " = " + ((control != null) ? control.Text : "<missing>"));
		}
		string[] array2 = new string[2] { "_clbHardwareId", "_clbModelId" };
		foreach (string text2 in array2)
		{
			CheckedListBox checkedListBox = Field(form, text2) as CheckedListBox;
			stringBuilder.AppendLine(text2 + ":");
			if (checkedListBox == null)
			{
				continue;
			}
			foreach (object item in checkedListBox.Items)
			{
				stringBuilder.AppendLine("    " + item);
			}
		}
		stringBuilder.AppendLine("_strPrimaryCategory = " + Field(form, "_strPrimaryCategory"));
		RadioListBox(form, stringBuilder);
		File.WriteAllText(Path.Combine(Path.GetTempPath(), "DeviceMetadataWizardFix-selftest.txt"), stringBuilder.ToString());
	}

	private static void RadioListBox(Form form, StringBuilder sb)
	{
		ListBox listBox = Field(form, "_rlbPrimaryCategory") as ListBox;
		if (listBox == null)
		{
			FieldInfo[] fields = form.GetType().GetFields(BindingFlags.Instance | BindingFlags.NonPublic);
			foreach (FieldInfo fieldInfo in fields)
			{
				if (fieldInfo.FieldType.Name == "RadioListBox")
				{
					listBox = fieldInfo.GetValue(form) as ListBox;
				}
			}
		}
		if (listBox != null)
		{
			sb.AppendLine("Primary category list: " + listBox.Items.Count + " item(s), selected = " + listBox.SelectedItem);
		}
	}
}
