// Copyright (c) aicd0. All rights reserved.
// Licensed under the GNU General Public License v3.0 or later.

using System.IO;
using System.Threading.Tasks;

using SinePlayer.Common.Storage;
using SinePlayer.Core.Imaging;

namespace SinePlayer.Helpers.Imaging;

internal static class ImageSourceResolver
{
    public static async Task<IImageSource?> Resolve(string? uri)
    {
        if (string.IsNullOrEmpty(uri))
        {
            return null;
        }

        if (ResourceUri.TryParse(uri, out ResourceUri? resourceUri))
        {
            return await resourceUri.ResolveImage();
        }

        return File.Exists(uri) ? new LocalFileImageSource(uri) : null;
    }
}
