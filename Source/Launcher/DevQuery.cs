using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

internal static class DevQuery
{
	private struct DEVPROPKEY
	{
		public Guid fmtid;

		public uint pid;
	}

	private struct DEVPROPCOMPKEY
	{
		public DEVPROPKEY Key;

		public int Store;

		public IntPtr LocaleName;
	}

	private struct DEVPROPERTY
	{
		public DEVPROPCOMPKEY CompKey;

		public uint Type;

		public uint BufferSize;

		public IntPtr Buffer;
	}

	private const int DevObjectTypeDeviceContainer = 2;

	private const int DevQueryFlagAllProperties = 2;

	[DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)]
	private static extern int DevGetObjectProperties(int objectType, string objectId, int flags, uint cRequested, IntPtr requested, out uint cProps, out IntPtr props);

	[DllImport("cfgmgr32.dll")]
	private static extern void DevFreeObjectProperties(uint cProps, IntPtr props);

	public static Dictionary<string, object> ContainerProperties(string containerId)
	{
		Dictionary<string, object> dictionary = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);
		uint cProps;
		IntPtr props;
		try
		{
			if (DevGetObjectProperties(2, containerId, 2, 0u, IntPtr.Zero, out cProps, out props) != 0)
			{
				return dictionary;
			}
		}
		catch (Exception)
		{
			return dictionary;
		}
		int num = Marshal.SizeOf(typeof(DEVPROPERTY));
		for (int i = 0; i < cProps; i++)
		{
			DEVPROPERTY dEVPROPERTY = (DEVPROPERTY)Marshal.PtrToStructure(new IntPtr(props.ToInt64() + (long)i * (long)num), typeof(DEVPROPERTY));
			if (!(dEVPROPERTY.Buffer == IntPtr.Zero) && dEVPROPERTY.BufferSize != 0)
			{
				object obj = null;
				if (dEVPROPERTY.Type == 18)
				{
					obj = Marshal.PtrToStringUni(dEVPROPERTY.Buffer);
				}
				else if (dEVPROPERTY.Type == 8210)
				{
					string text = Marshal.PtrToStringUni(dEVPROPERTY.Buffer, (int)dEVPROPERTY.BufferSize / 2);
					char[] separator = new char[1];
					obj = text.Split(separator, StringSplitOptions.RemoveEmptyEntries);
				}
				else if (dEVPROPERTY.Type == 13 && dEVPROPERTY.BufferSize >= 16)
				{
					byte[] array = new byte[16];
					Marshal.Copy(dEVPROPERTY.Buffer, array, 0, 16);
					obj = new Guid(array);
				}
				if (obj != null)
				{
					dictionary[dEVPROPERTY.CompKey.Key.fmtid.ToString() + "," + dEVPROPERTY.CompKey.Key.pid] = obj;
				}
			}
		}
		DevFreeObjectProperties(cProps, props);
		return dictionary;
	}
}
