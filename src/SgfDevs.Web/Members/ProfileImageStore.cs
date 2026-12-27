using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using Umbraco.Cms.Core;
using Umbraco.Cms.Core.IO;
using Umbraco.Cms.Core.Models;
using Umbraco.Cms.Core.PropertyEditors;
using Umbraco.Cms.Core.Services;
using Umbraco.Cms.Core.Strings;
using Umbraco.Extensions;

namespace SgfDevs.Members;

public sealed class ProfileImageStore(
    IMediaService media,
    MediaFileManager files,
    MediaUrlGeneratorCollection mediaUrls,
    IShortStringHelper strings,
    IContentTypeBaseServiceProvider contentTypes)
{
    internal IMedia? MemberMediaFolder()
    {
        return media.GetRootMedia().FirstOrDefault(item =>
            item.Name.InvariantEquals("Members") &&
            !item.Trashed &&
            item.ContentType.Alias == Constants.Conventions.MediaTypes.Folder);
    }

    internal bool IsMemberImage(Guid key)
    {
        var folder = MemberMediaFolder();
        var image = media.GetById(key);
        return folder != null && image is { Trashed: false, ContentType.Alias: Constants.Conventions.MediaTypes.Image }
            && image.ParentId == folder.Id;
    }

    internal Guid? Save(IMedia folder, Stream image, string extension)
    {
        var name = Guid.NewGuid().ToString("N");
        var item = media.CreateMedia(name, folder, Constants.Conventions.MediaTypes.Image);

        image.Position = 0;
        item.SetValue(files, mediaUrls, strings, contentTypes, Constants.Conventions.Media.File, name + extension, image);

        var saved = media.Save(item);
        return saved.Success ? item.Key : null;
    }

    internal static string ImagePicker(Guid mediaKey) => JsonSerializer.Serialize(new[]
    {
        new { key = Guid.NewGuid(), mediaKey, crops = Array.Empty<object>() }
    });
}
