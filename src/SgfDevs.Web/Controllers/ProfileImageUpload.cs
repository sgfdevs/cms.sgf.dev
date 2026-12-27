using System;
using System.IO;
using System.Security.Cryptography;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Http;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.Formats;
using SixLabors.ImageSharp.Formats.Gif;
using SixLabors.ImageSharp.Formats.Jpeg;
using SixLabors.ImageSharp.Formats.Png;
using SixLabors.ImageSharp.PixelFormats;

namespace SGFDevs.Controllers;

internal static class ProfileImageUpload
{
    internal const int MaxBytes = 10 * 1024 * 1024;
    private const int MaxDimension = 8192;
    private const int MaxPixels = 16 * 1024 * 1024;
    private const int MaxFrames = 100;

    internal static string? Encode(IFormFile image, Stream output)
    {
        if (image.Length is <= 0 or > MaxBytes)
        {
            return null;
        }

        using var input = image.OpenReadStream();
        try
        {
            var format = Image.DetectFormat(input);
            var extension = format switch
            {
                PngFormat => ".png",
                JpegFormat => ".jpg",
                GifFormat => ".gif",
                _ => null
            };
            if (extension == null)
            {
                return null;
            }

            input.Position = 0;
            var info = Image.Identify(new DecoderOptions { SkipMetadata = true, MaxFrames = 1 }, input);
            if (info.Width is <= 0 or > MaxDimension || info.Height is <= 0 or > MaxDimension)
            {
                return null;
            }

            var frameLimit = Math.Min(MaxFrames, MaxPixels / (info.Width * info.Height));
            if (frameLimit == 0)
            {
                return null;
            }

            input.Position = 0;
            var options = new DecoderOptions { SkipMetadata = true, MaxFrames = (uint)frameLimit + 1 };
            using var decoded = Image.Load<Rgba32>(options, input);
            if (decoded.Frames.Count > frameLimit || decoded.Size != info.Size)
            {
                return null;
            }

            decoded.Save(output, format);
            return output.Length <= MaxBytes ? extension : null;
        }
        catch (Exception exception) when (exception is ImageFormatException or NotSupportedException or EndOfStreamException)
        {
            return null;
        }
    }

    private static ITimeLimitedDataProtector Protector(IDataProtectionProvider protection, Guid memberKey) =>
        protection.CreateProtector("SGFDevs.ProfileImage.v1", memberKey.ToString("N")).ToTimeLimitedDataProtector();

    internal static string CreateToken(IDataProtectionProvider protection, Guid memberKey, Guid mediaKey) =>
        Protector(protection, memberKey).Protect(mediaKey.ToString("N"), TimeSpan.FromHours(1));

    internal static Guid? ReadToken(IDataProtectionProvider protection, Guid memberKey, string token)
    {
        try
        {
            var value = Protector(protection, memberKey).Unprotect(token);
            return Guid.ParseExact(value, "N");
        }
        catch (CryptographicException)
        {
            return null;
        }
    }
}
