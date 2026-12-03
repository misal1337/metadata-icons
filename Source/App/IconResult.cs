using System.Collections.Generic;
using System.Linq;

internal class IconResult
{
	public List<IconEntry> Entries = new List<IconEntry>();

	public int SourceW;

	public int SourceH;

	public bool CornerFixed;

	public bool Has512 => Entries.Any((IconEntry e) => e.Size == 512);
}
