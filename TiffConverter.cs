using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;

namespace JbigConverter
{
    /// <summary>
    ///  TIFF JBIG Converter using native libjbig.dll
    /// High quality conversion - requires libjbig.dll
    /// 
    /// CORRECTED: Uses LSB-first bit ordering without Gray code conversion
    /// </summary>
    public static class TiffConverter
    {
        #region Native JBIG Library P/Invoke

        private const string JBIG_DLL = "libjbig.dll";

        [DllImport(JBIG_DLL, CallingConvention = CallingConvention.Cdecl)]
        private static extern void jbg_dec_init(IntPtr state);

        [DllImport(JBIG_DLL, CallingConvention = CallingConvention.Cdecl)]
        private static extern int jbg_dec_in(IntPtr state, byte[] data, UIntPtr len, out UIntPtr cnt);

        [DllImport(JBIG_DLL, CallingConvention = CallingConvention.Cdecl)]
        private static extern IntPtr jbg_dec_getimage(IntPtr state, int plane);

        [DllImport(JBIG_DLL, CallingConvention = CallingConvention.Cdecl)]
        private static extern uint jbg_dec_getwidth(IntPtr state);

        [DllImport(JBIG_DLL, CallingConvention = CallingConvention.Cdecl)]
        private static extern uint jbg_dec_getheight(IntPtr state);

        [DllImport(JBIG_DLL, CallingConvention = CallingConvention.Cdecl)]
        private static extern void jbg_dec_free(IntPtr state);

        #endregion

        #region Constants

        private const int COMPRESSION_JBIG = 34661;
        private const int STATE_BUFFER_SIZE = 8192;

        #endregion

        #region Public Methods

        /// <summary>
        /// Check if a TIFF file uses JBIG compression
        /// </summary>
        public static bool IsJbigTiff(byte[] tiffData)
        {
            try
            {
                var info = ParseTiffHeader(tiffData);
                return info.Compression == COMPRESSION_JBIG;
            }
            catch
            {
                return false;
            }
        }

        /// <summary>
        /// Convert JBIG TIFF to PNG byte array (high quality)
        /// </summary>
        public static byte[] ConvertToPng(byte[] tiffData)
        {
            using (var bitmap = ConvertToBitmap(tiffData))
            {
                using (var ms = new MemoryStream())
                {
                    bitmap.Save(ms, ImageFormat.Png);
                    return ms.ToArray();
                }
            }
        }

        /// <summary>
        /// Convert JBIG TIFF to JPEG byte array
        /// </summary>
        public static byte[] ConvertToJpeg(byte[] tiffData, int quality = 90)
        {
            using (var bitmap = ConvertToBitmap(tiffData))
            {
                using (var ms = new MemoryStream())
                {
                    var encoder = GetEncoder(ImageFormat.Jpeg);
                    var encoderParams = new EncoderParameters(1);
                    encoderParams.Param[0] = new EncoderParameter(
                        System.Drawing.Imaging.Encoder.Quality, (long)quality);
                    bitmap.Save(ms, encoder, encoderParams);
                    return ms.ToArray();
                }
            }
        }

        /// <summary>
        /// Convert JBIG TIFF to Bitmap (high quality)
        /// </summary>
        public static Bitmap ConvertToBitmap(byte[] tiffData)
        {
            // Parse TIFF header
            var tiffInfo = ParseTiffHeader(tiffData);

            if (tiffInfo.Compression != COMPRESSION_JBIG)
            {
                throw new NotSupportedException(
                    $"Only JBIG compression (34661) is supported. Found: {tiffInfo.Compression}");
            }

            // Extract JBIG data
            byte[] jbigData = new byte[tiffInfo.StripByteCount];
            Array.Copy(tiffData, tiffInfo.StripOffset, jbigData, 0, tiffInfo.StripByteCount);

            // Decode JBIG using native library
            byte[][] planes = DecodeJbigNative(jbigData, tiffInfo.BitsPerSample);

            // Combine planes and create bitmap
            // CORRECTED: Using LSB-first without Gray code
            return CreateBitmapFromPlanes(planes, tiffInfo.Palette,
                tiffInfo.Width, tiffInfo.Height, tiffInfo.BitsPerSample);
        }

        /// <summary>
        /// Check if libjbig.dll is available
        /// </summary>
        public static bool IsLibraryAvailable()
        {
            try
            {
                IntPtr state = Marshal.AllocHGlobal(STATE_BUFFER_SIZE);
                try
                {
                    jbg_dec_init(state);
                    jbg_dec_free(state);
                    return true;
                }
                finally
                {
                    Marshal.FreeHGlobal(state);
                }
            }
            catch (DllNotFoundException)
            {
                return false;
            }
            catch (EntryPointNotFoundException)
            {
                return false;
            }
        }

        #endregion

        #region Private Methods - JBIG Decoding

        private static byte[][] DecodeJbigNative(byte[] jbigData, int numPlanes)
        {
            IntPtr state = Marshal.AllocHGlobal(STATE_BUFFER_SIZE);

            try
            {
                // Initialize decoder
                jbg_dec_init(state);

                // Decode
                UIntPtr cnt;
                int result = jbg_dec_in(state, jbigData, (UIntPtr)jbigData.Length, out cnt);

                if (result != 0 && result != 1)
                {
                    throw new InvalidOperationException($"JBIG decoding failed with error: {result}");
                }

                // Get dimensions
                uint width = jbg_dec_getwidth(state);
                uint height = jbg_dec_getheight(state);
                int bytesPerLine = ((int)width + 7) / 8;

                // Extract each plane
                byte[][] planes = new byte[numPlanes][];

                for (int p = 0; p < numPlanes; p++)
                {
                    IntPtr planePtr = jbg_dec_getimage(state, p);
                    if (planePtr == IntPtr.Zero)
                    {
                        throw new InvalidOperationException($"Failed to get plane {p}");
                    }

                    int planeSize = bytesPerLine * (int)height;
                    planes[p] = new byte[planeSize];
                    Marshal.Copy(planePtr, planes[p], 0, planeSize);
                }

                return planes;
            }
            finally
            {
                jbg_dec_free(state);
                Marshal.FreeHGlobal(state);
            }
        }

        private static Bitmap CreateBitmapFromPlanes(byte[][] planes, Color[] palette,
            int width, int height, int numPlanes)
        {
            int bytesPerLine = (width + 7) / 8;

            // Create bitmap
            var bitmap = new Bitmap(width, height, PixelFormat.Format24bppRgb);
            var bmpData = bitmap.LockBits(
                new Rectangle(0, 0, width, height),
                ImageLockMode.WriteOnly,
                PixelFormat.Format24bppRgb);

            try
            {
                int stride = bmpData.Stride;
                byte[] pixels = new byte[stride * height];

                for (int y = 0; y < height; y++)
                {
                    for (int x = 0; x < width; x++)
                    {
                        int byteIdx = y * bytesPerLine + x / 8;
                        int bitIdx = 7 - (x % 8);

                        // CORRECTED: LSB-first ordering (plane 0 = bit 0, plane 5 = bit 5)
                        // NO Gray code conversion
                        int colorIndex = 0;
                        for (int p = 0; p < numPlanes; p++)
                        {
                            int bit = (planes[p][byteIdx] >> bitIdx) & 1;
                            colorIndex |= bit << p;  // LSB-first: plane 0 goes to bit 0
                        }

                        // Get color from palette
                        Color color = (colorIndex < palette.Length) ? palette[colorIndex] : Color.Black;

                        // Set pixel (BGR format)
                        int offset = y * stride + x * 3;
                        pixels[offset] = color.B;
                        pixels[offset + 1] = color.G;
                        pixels[offset + 2] = color.R;
                    }
                }

                Marshal.Copy(pixels, 0, bmpData.Scan0, pixels.Length);
            }
            finally
            {
                bitmap.UnlockBits(bmpData);
            }

            return bitmap;
        }

        #endregion

        #region Private Methods - TIFF Parsing

        private class TiffInfo
        {
            public int Width;
            public int Height;
            public int BitsPerSample;
            public int Compression;
            public int StripOffset;
            public int StripByteCount;
            public Color[] Palette;
        }

        private static TiffInfo ParseTiffHeader(byte[] data)
        {
            var info = new TiffInfo();

            bool isLittleEndian = (data[0] == 0x49 && data[1] == 0x49);
            uint ifdOffset = ReadUInt32(data, 4, isLittleEndian);
            ushort numEntries = ReadUInt16(data, (int)ifdOffset, isLittleEndian);

            int entryOffset = (int)ifdOffset + 2;
            for (int i = 0; i < numEntries; i++)
            {
                ushort tag = ReadUInt16(data, entryOffset, isLittleEndian);
                ushort fieldType = ReadUInt16(data, entryOffset + 2, isLittleEndian);
                uint count = ReadUInt32(data, entryOffset + 4, isLittleEndian);
                uint valueOffset = ReadUInt32(data, entryOffset + 8, isLittleEndian);

                switch (tag)
                {
                    case 256: // ImageWidth
                        info.Width = fieldType == 3 ? (int)(valueOffset & 0xFFFF) : (int)valueOffset;
                        break;
                    case 257: // ImageLength
                        info.Height = fieldType == 3 ? (int)(valueOffset & 0xFFFF) : (int)valueOffset;
                        break;
                    case 258: // BitsPerSample
                        info.BitsPerSample = (int)(valueOffset & 0xFFFF);
                        break;
                    case 259: // Compression
                        info.Compression = (int)(valueOffset & 0xFFFF);
                        break;
                    case 273: // StripOffsets
                        info.StripOffset = (int)valueOffset;
                        break;
                    case 279: // StripByteCounts
                        info.StripByteCount = (int)valueOffset;
                        break;
                    case 320: // ColorMap
                        info.Palette = ReadColorMap(data, (int)valueOffset, (int)count, isLittleEndian);
                        break;
                }
                entryOffset += 12;
            }

            // Default palette if not found
            if (info.Palette == null)
            {
                info.Palette = CreateGrayPalette(1 << info.BitsPerSample);
            }

            return info;
        }

        private static Color[] ReadColorMap(byte[] data, int offset, int count, bool isLittleEndian)
        {
            int numColors = count / 3;
            var colors = new Color[numColors];

            for (int i = 0; i < numColors; i++)
            {
                ushort r = ReadUInt16(data, offset + i * 2, isLittleEndian);
                ushort g = ReadUInt16(data, offset + (numColors + i) * 2, isLittleEndian);
                ushort b = ReadUInt16(data, offset + (2 * numColors + i) * 2, isLittleEndian);

                colors[i] = Color.FromArgb(
                    (int)(r * 255 / 65535),
                    (int)(g * 255 / 65535),
                    (int)(b * 255 / 65535)
                );
            }

            return colors;
        }

        private static Color[] CreateGrayPalette(int numColors)
        {
            var colors = new Color[numColors];
            for (int i = 0; i < numColors; i++)
            {
                int gray = (i * 255) / Math.Max(1, numColors - 1);
                colors[i] = Color.FromArgb(gray, gray, gray);
            }
            return colors;
        }

        private static ushort ReadUInt16(byte[] data, int offset, bool littleEndian)
        {
            if (littleEndian)
                return (ushort)(data[offset] | (data[offset + 1] << 8));
            return (ushort)((data[offset] << 8) | data[offset + 1]);
        }

        private static uint ReadUInt32(byte[] data, int offset, bool littleEndian)
        {
            if (littleEndian)
                return (uint)(data[offset] | (data[offset + 1] << 8) |
                             (data[offset + 2] << 16) | (data[offset + 3] << 24));
            return (uint)((data[offset] << 24) | (data[offset + 1] << 16) |
                         (data[offset + 2] << 8) | data[offset + 3]);
        }

        private static ImageCodecInfo GetEncoder(ImageFormat format)
        {
            foreach (var codec in ImageCodecInfo.GetImageEncoders())
            {
                if (codec.FormatID == format.Guid)
                    return codec;
            }
            return null;
        }

        #endregion
    }
}
