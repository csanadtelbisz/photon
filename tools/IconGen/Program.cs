using NetVips;

// Usage: dotnet run --project tools/IconGen -- <icon.svg> <output dir>
// Writes icon.png (256px) and icon.ico (16..256px, PNG-compressed) for the app window and executable.
var svg = args.Length > 0 ? args[0] : "icon.svg";
var outDir = args.Length > 1 ? args[1] : "src/Photon.App/Assets";
Directory.CreateDirectory(outDir);

int[] sizes = [16, 24, 32, 48, 64, 128, 256];
var pngs = sizes.Select(s =>
{
    using var img = Image.Thumbnail(svg, s, s);
    return img.PngsaveBuffer();
}).ToList();

File.WriteAllBytes(Path.Combine(outDir, "icon.png"), pngs[^1]);

using var ico = new BinaryWriter(File.Create(Path.Combine(outDir, "icon.ico")));
ico.Write((short)0);
ico.Write((short)1);
ico.Write((short)sizes.Length);
var offset = 6 + 16 * sizes.Length;
for (var i = 0; i < sizes.Length; i++)
{
    ico.Write((byte)(sizes[i] == 256 ? 0 : sizes[i]));
    ico.Write((byte)(sizes[i] == 256 ? 0 : sizes[i]));
    ico.Write((byte)0);
    ico.Write((byte)0);
    ico.Write((short)1);
    ico.Write((short)32);
    ico.Write(pngs[i].Length);
    ico.Write(offset);
    offset += pngs[i].Length;
}

foreach (var p in pngs) ico.Write(p);
Console.WriteLine($"Wrote icon.png and icon.ico to {outDir}");
