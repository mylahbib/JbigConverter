#  TIFF JBIG Converter

A .NET library to convert TIFF files with JBIG compression (compression code 34661) .

[![License: MIT](https://img.shields.io/badge/License-MIT-yellow.svg)](https://opensource.org/licenses/MIT)
[![.NET](https://img.shields.io/badge/.NET-4.6.1%2B%20%7C%20Core%203.1%2B%20%7C%205%2B-blue)](https://dotnet.microsoft.com/)

## The Problem

 GED systems export TIFF images using a rare combination:
- **JBIG compression** (TIFF compression code 34661)
- **6-bit color depth** (64-color palette)
- **Multi-plane bit encoding** (6 separate bit planes)

This format is **not supported** by standard image libraries:

| Tool/Library | Error |
|--------------|-------|
| Windows Paint | Cannot open file |
| GIMP | "Unsupported bit depth: 6" |
| ImageMagick | "Cannot handle images with 6-bit samples" |
| System.Drawing | Cannot decode |
| LibTiff.NET | "JBIG compression not supported" |
| OpenCV | "Invalid bitsperpixel" |

## The Solution

This library uses the native **libjbig** library (JBIG-KIT) to properly decode the JBIG compressed data, then reconstructs the image using the correct bit-plane combination method.

### Key Technical Details

- **Bit ordering**: LSB-first (plane 0 → bit 0, plane 5 → bit 5)
- **No Gray code conversion** (unlike standard JBIG multi-bit encoding)
- **Palette**: 64 RGB colors stored in TIFF ColorMap tag

---

## Installation

### 1. Add the C# file to your project

Copy `TiffConverter.cs` to your project.

### 2. Add the native DLL

Copy `libjbig.dll` to your project's output directory:
- `bin/Debug/` for debug builds
- `bin/Release/` for release builds

Or add it to your project with "Copy to Output Directory" = "Copy if newer".

#### For .csproj (SDK-style):
```xml
<ItemGroup>
  <None Include="libjbig.dll">
    <CopyToOutputDirectory>PreserveNewest</CopyToOutputDirectory>
  </None>
</ItemGroup>
```

#### For different architectures (x64/x86):
```xml
<ItemGroup>
  <None Include="native\x64\libjbig.dll" Condition="'$(Platform)'=='x64'">
    <CopyToOutputDirectory>PreserveNewest</CopyToOutputDirectory>
  </None>
  <None Include="native\x86\libjbig.dll" Condition="'$(Platform)'=='x86'">
    <CopyToOutputDirectory>PreserveNewest</CopyToOutputDirectory>
  </None>
</ItemGroup>
```

### 3. For .NET Core / .NET 5+ only

Add the System.Drawing.Common NuGet package:

```bash
dotnet add package System.Drawing.Common
```

---

## Usage

### Basic Conversion

```csharp
using JbigConverter;

// Convert TIFF to PNG
byte[] tiffData = File.ReadAllBytes("document.tif");
byte[] pngData = TiffConverter.ConvertToPng(tiffData);
File.WriteAllBytes("document.png", pngData);
```

### Convert to JPEG

```csharp
byte[] jpegData = TiffConverter.ConvertToJpeg(tiffData, quality: 90);
File.WriteAllBytes("document.jpg", jpegData);
```

### Convert to Bitmap

```csharp
using (Bitmap bitmap = TiffConverter.ConvertToBitmap(tiffData))
{
    // Use the bitmap...
    bitmap.Save("document.bmp");
}
```

### Check if File is JBIG TIFF

```csharp
if (TiffConverter.IsJbigTiff(tiffData))
{
    // It's a JBIG compressed TIFF
    byte[] pngData = TiffConverter.ConvertToPng(tiffData);
}
```

### Check if DLL is Available

```csharp
if (!TiffConverter.IsLibraryAvailable())
{
    throw new Exception("libjbig.dll not found!");
}
```

---

## Integration Examples

### With LibTiff.NET (BitMiracle)

If you're using LibTiff.NET and encounter JBIG files:

```csharp
using BitMiracle.LibTiff.Classic;
using JbigConverter;

public byte[] ProcessTiffImage(byte[] imageBytes)
{
    // Check for JBIG compression first (LibTiff doesn't support it)
    if (TiffConverter.IsJbigTiff(imageBytes))
    {
        Console.WriteLine("Detected JBIG compression ( format)");
        return TiffConverter.ConvertToPng(imageBytes);
    }

    // Standard TIFF processing with LibTiff
    using (var ms = new MemoryStream(imageBytes))
    using (var tif = Tiff.ClientOpen("tiff", "r", ms, new TiffStream()))
    {
            // Your existing LibTiff processing...
        
    }
    
    return imageBytes;
}
```

### ASP.NET Web API

```csharp
[HttpPost("convert")]
public IActionResult ConvertTiff(IFormFile file)
{
    using var ms = new MemoryStream();
    file.CopyTo(ms);
    byte[] tiffData = ms.ToArray();
    
    if (!TiffConverter.IsJbigTiff(tiffData))
    {
        return BadRequest("Not a JBIG TIFF file");
    }
    
    byte[] pngData = TiffConverter.ConvertToPng(tiffData);
    return File(pngData, "image/png", "converted.png");
}
```

### Batch Processing

```csharp
public void ConvertAllTiffFiles(string inputFolder, string outputFolder)
{
    foreach (string file in Directory.GetFiles(inputFolder, "*.tif"))
    {
        try
        {
            byte[] tiffData = File.ReadAllBytes(file);
            
            if (TiffConverter.IsJbigTiff(tiffData))
            {
                byte[] pngData = TiffConverter.ConvertToPng(tiffData);
                string outputPath = Path.Combine(outputFolder, 
                    Path.GetFileNameWithoutExtension(file) + ".png");
                File.WriteAllBytes(outputPath, pngData);
                Console.WriteLine($"✓ Converted: {Path.GetFileName(file)}");
            }
            else
            {
                Console.WriteLine($"⊘ Skipped (not JBIG): {Path.GetFileName(file)}");
            }
        }
        catch (Exception ex)
        {
            Console.WriteLine($"✗ Error: {Path.GetFileName(file)} - {ex.Message}");
        }
    }
}
```

### Windows Forms Application

```csharp
private void btnConvert_Click(object sender, EventArgs e)
{
    using (OpenFileDialog ofd = new OpenFileDialog())
    {
        ofd.Filter = "TIFF files (*.tif)|*.tif|All files (*.*)|*.*";
        
        if (ofd.ShowDialog() == DialogResult.OK)
        {
            byte[] tiffData = File.ReadAllBytes(ofd.FileName);
            
            if (TiffConverter.IsJbigTiff(tiffData))
            {
                using (Bitmap bmp = TiffConverter.ConvertToBitmap(tiffData))
                {
                    pictureBox1.Image = new Bitmap(bmp); // Clone for display
                }
                MessageBox.Show("Conversion successful!", "Success");
            }
            else
            {
                MessageBox.Show("This is not a JBIG TIFF file.", "Error");
            }
        }
    }
}
```

---

## API Reference

### TiffConverter Class

| Method | Description | Returns |
|--------|-------------|---------|
| `IsJbigTiff(byte[] tiffData)` | Check if TIFF uses JBIG compression (code 34661) | `bool` |
| `IsLibraryAvailable()` | Check if libjbig.dll is loaded successfully | `bool` |
| `ConvertToPng(byte[] tiffData)` | Convert JBIG TIFF to PNG | `byte[]` |
| `ConvertToJpeg(byte[] tiffData, int quality = 90)` | Convert JBIG TIFF to JPEG | `byte[]` |
| `ConvertToBitmap(byte[] tiffData)` | Convert JBIG TIFF to Bitmap | `Bitmap` |

### Exceptions

| Exception | Cause |
|-----------|-------|
| `DllNotFoundException` | libjbig.dll not found |
| `NotSupportedException` | Not a JBIG compressed TIFF |
| `InvalidOperationException` | JBIG decoding failed |

---

## Technical Background

### TIFF Structure

 JBIG TIFF files have the following structure:

```
Offset    Content
------    -------
0-7       TIFF Header (II + magic 42 + IFD offset)
8-xxx     IFD (Image File Directory)
          - Tag 256: ImageWidth
          - Tag 257: ImageLength  
          - Tag 258: BitsPerSample = 6
          - Tag 259: Compression = 34661 (JBIG)
          - Tag 273: StripOffsets
          - Tag 279: StripByteCounts
          - Tag 320: ColorMap (64 RGB colors × 16-bit = 384 bytes)
xxx-end   JBIG compressed data (6 bit planes)
```

### JBIG Decoding Process

```
┌─────────────────┐
│  TIFF File      │
└────────┬────────┘
         │
         ▼
┌─────────────────┐
│ Parse TIFF Tags │ → Extract: dimensions, palette, JBIG data offset
└────────┬────────┘
         │
         ▼
┌─────────────────┐
│ libjbig decode  │ → Returns 6 separate bit planes
└────────┬────────┘
         │
         ▼
┌─────────────────┐
│ Combine planes  │ → LSB-first: plane0→bit0, plane5→bit5
│ (LSB-first)     │
└────────┬────────┘
         │
         ▼
┌─────────────────┐
│ Apply palette   │ → Map 6-bit index (0-63) to RGB color
└────────┬────────┘
         │
         ▼
┌─────────────────┐
│   PNG/JPEG      │
└─────────────────┘
```

### Why Standard JBIG Decoders Fail

| Aspect | Standard JBIG |  JBIG |
|--------|---------------|-------------|
| Bit ordering | MSB-first | **LSB-first** |
| Gray code | Yes | **No** |
| Result | Garbled image | Correct image |

This is why even tools that support JBIG compression produce incorrect/garbled output for  files.

---

## Requirements

| Platform | Requirements |
|----------|--------------|
| .NET Framework | 4.6.1 or higher |
| .NET Core | 3.1 or higher |
| .NET | 5, 6, 7, or 8 |

### Dependencies

- **System.Drawing.Common** - Included in .NET Framework, NuGet package for .NET Core/5+
- **libjbig.dll** - Included in this package

---

## Troubleshooting

### "DllNotFoundException: libjbig.dll"

**Cause**: The native DLL is not in the application directory.

**Solution**: Copy `libjbig.dll` to the same folder as your `.exe` file.

### "BadImageFormatException"

**Cause**: Architecture mismatch (32-bit vs 64-bit).

**Solution**: 
- For x64 applications: use `libjbig.dll` (x64)
- For x86 applications: use `libjbig.dll` (x86)

### "NotSupportedException: Only JBIG compression (34661) is supported"

**Cause**: The file is not a JBIG-compressed TIFF.

**Solution**: This converter only handles JBIG compression. Use standard libraries for other TIFF formats.

### Output image has wrong colors

**Cause**: TIFF file missing ColorMap tag.

**Solution**: Files without a palette will use a default grayscale palette. This is expected for some files.

### Low quality / blurry output

**Cause**: Incorrect bit-plane combination method.

**Solution**: Ensure you're using version 1.0.1 or later with LSB-first ordering.

---

## File Contents

```
JbigConverter/
├── TiffConverter.cs   # Main converter class
├── libjbig.dll              # Native JBIG library (x64)
├── libjbig_x86.dll          # Native JBIG library (x86) - optional
└── README.md                # This file
```

---

## License

MIT License - Feel free to use in commercial and open-source projects.

---

## Contributing

Contributions are welcome! Please open an issue or submit a pull request.

### Building libjbig.dll from source

If you need to build the native DLL yourself, use [JBIG-KIT](https://www.cl.cam.ac.uk/~mgk25/jbigkit/) version 2.1.

---

## Acknowledgments

- [JBIG-KIT](https://www.cl.cam.ac.uk/~mgk25/jbigkit/) by Markus Kuhn
- ITU-T T.82 / ISO 11544 JBIG standard

---

## Version History

| Version | Date | Changes |
|---------|------|---------|
| 1.0.0 | 2025 | Initial release |
| 1.0.1 | 2025 | Fixed bit plane ordering (LSB-first, no Gray code) |

---

## Keywords

TIFF, JBIG, GED, Document Management, Image Conversion, 6-bit, Palette, T.82, T.85, ECM, DMS, Archive, Scan
