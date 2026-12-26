using System;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using SgfDevs.Events.Sync.Sessionize;
using Umbraco.Cms.Core;
using Umbraco.Cms.Core.IO;
using Umbraco.Cms.Core.Models;
using Umbraco.Cms.Core.PropertyEditors;
using Umbraco.Cms.Core.Services;
using Umbraco.Cms.Core.Strings;
using Umbraco.Extensions;

namespace SgfDevs.Events.Sync;

public class SessionizeSpeakerMediaService
{
    private const string ImportedSpeakersFolderName = "Imported Speakers";
    private const string EventsFolderName = "Events";
    private const int SystemUserId = -1;

    private readonly IHttpClientFactory _httpClientFactory;
    private readonly IMediaService _mediaService;
    private readonly MediaFileManager _mediaFileManager;
    private readonly IShortStringHelper _shortStringHelper;
    private readonly IContentTypeBaseServiceProvider _contentTypeBaseServiceProvider;
    private readonly MediaUrlGeneratorCollection _mediaUrlGeneratorCollection;
    private readonly ILogger<SessionizeSpeakerMediaService> _logger;

    public SessionizeSpeakerMediaService(
        IHttpClientFactory httpClientFactory,
        IMediaService mediaService,
        MediaFileManager mediaFileManager,
        IShortStringHelper shortStringHelper,
        IContentTypeBaseServiceProvider contentTypeBaseServiceProvider,
        MediaUrlGeneratorCollection mediaUrlGeneratorCollection,
        ILogger<SessionizeSpeakerMediaService> logger)
    {
        _httpClientFactory = httpClientFactory;
        _mediaService = mediaService;
        _mediaFileManager = mediaFileManager;
        _shortStringHelper = shortStringHelper;
        _contentTypeBaseServiceProvider = contentTypeBaseServiceProvider;
        _mediaUrlGeneratorCollection = mediaUrlGeneratorCollection;
        _logger = logger;
    }

    public async Task<ExternalPresenter> ImportProfileImageAsync(ExternalPresenter presenter, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(presenter.SessionizeSpeakerId))
        {
            return presenter;
        }

        try
        {
            var eventsFolder = _mediaService.GetRootMedia().FirstOrDefault(media => media.Name.InvariantEquals(EventsFolderName));
            var speakersFolder = FindChild(eventsFolder, ImportedSpeakersFolderName);
            var mediaName = $"Sessionize Speaker {presenter.SessionizeSpeakerId}";
            var image = FindChild(speakersFolder, mediaName);

            if (image == null)
            {
                if (string.IsNullOrWhiteSpace(presenter.ProfileImageUrl))
                {
                    return presenter;
                }

                using var stream = await DownloadImageAsync(presenter.ProfileImageUrl, cancellationToken);
                if (stream == null)
                {
                    return presenter;
                }

                eventsFolder ??= CreateFolder(EventsFolderName, Constants.System.Root);
                speakersFolder ??= CreateFolder(ImportedSpeakersFolderName, eventsFolder.Id);
                image = _mediaService.CreateMedia(mediaName, speakersFolder.Id, Constants.Conventions.MediaTypes.Image, SystemUserId);
                image.SetValue(
                    _mediaFileManager,
                    _mediaUrlGeneratorCollection,
                    _shortStringHelper,
                    _contentTypeBaseServiceProvider,
                    Constants.Conventions.Media.File,
                    BuildFileName(presenter),
                    stream);

                SaveMedia(image);
            }

            return presenter with { ProfileImageUdi = new GuidUdi(Constants.UdiEntityType.Media, image.Key).ToString() };
        }
        catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
        {
            _logger.LogWarning(exception, "Failed to import Sessionize speaker image for {SpeakerName} ({SpeakerId}).", presenter.Name, presenter.SessionizeSpeakerId);
            return presenter;
        }
    }

    private async Task<ReadOnlyMemoryStream?> DownloadImageAsync(string imageUrl, CancellationToken cancellationToken)
    {
        var client = _httpClientFactory.CreateClient();
        using var response = await client.GetAsync(imageUrl, cancellationToken);
        if (response.IsSuccessStatusCode == false)
        {
            _logger.LogInformation("Skipping speaker image import because {ImageUrl} returned status code {StatusCode}.", imageUrl, response.StatusCode);
            return null;
        }

        var bytes = await response.Content.ReadAsByteArrayAsync(cancellationToken);
        return bytes.Length == 0 ? null : new ReadOnlyMemoryStream(bytes);
    }

    private IMedia? FindChild(IMedia? parent, string name)
    {
        if (parent == null)
        {
            return null;
        }

        const int pageSize = 200;
        long pageIndex = 0;
        long totalRecords;
        do
        {
            var page = _mediaService.GetPagedChildren(parent.Id, pageIndex, pageSize, out totalRecords);
            var child = page.FirstOrDefault(media => media.Name.InvariantEquals(name));
            if (child != null)
            {
                return child;
            }

            pageIndex++;
        }
        while (pageIndex * pageSize < totalRecords);

        return null;
    }

    private IMedia CreateFolder(string name, int parentId)
    {
        var folder = _mediaService.CreateMedia(name, parentId, Constants.Conventions.MediaTypes.Folder, SystemUserId);
        SaveMedia(folder);
        return folder;
    }

    private void SaveMedia(IMedia media)
    {
        if (!_mediaService.Save(media, SystemUserId).Success)
        {
            throw new InvalidOperationException($"Could not save Sessionize media '{media.Name}'.");
        }
    }

    private static string BuildFileName(ExternalPresenter presenter)
    {
        var extension = ".jpg";
        if (Uri.TryCreate(presenter.ProfileImageUrl, UriKind.Absolute, out var imageUri))
        {
            var pathExtension = Path.GetExtension(imageUri.AbsolutePath);
            if (string.IsNullOrWhiteSpace(pathExtension) == false)
            {
                extension = pathExtension;
            }
        }

        return $"{presenter.SessionizeSpeakerId}{extension}";
    }
}
