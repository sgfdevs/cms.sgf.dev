using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using SgfDevs.Events.Sync.Sessionize;
using Umbraco.Cms.Core;
using Umbraco.Cms.Core.Models.Blocks;
using Umbraco.Cms.Core.Services;

namespace SgfDevs.Events.Sync;

public class ImportedPresenterBlockBuilder
{
    private const string PresenterPickerAlias = "presenterPicker";
    private const string NonMemberPresenterAlias = "nonMemberPresenter";

    private readonly IContentTypeService? _contentTypeService;
    private readonly Guid? _presenterPickerTypeKey;
    private readonly Guid? _nonMemberPresenterTypeKey;

    public ImportedPresenterBlockBuilder(IContentTypeService contentTypeService)
    {
        _contentTypeService = contentTypeService;
    }

    internal ImportedPresenterBlockBuilder(Guid presenterPickerTypeKey, Guid nonMemberPresenterTypeKey)
    {
        _presenterPickerTypeKey = presenterPickerTypeKey;
        _nonMemberPresenterTypeKey = nonMemberPresenterTypeKey;
    }

    public string? Build(Guid presentationKey, IReadOnlyList<ImportedPresenter> presenters, string? publishedPresenters = null)
    {
        if (presenters.Count == 0)
        {
            return string.Empty;
        }

        var presenterPickerTypeKey = _presenterPickerTypeKey
            ?? _contentTypeService?.Get(PresenterPickerAlias)?.Key
            ?? throw new InvalidOperationException($"Could not find content type '{PresenterPickerAlias}'.");
        var nonMemberPresenterTypeKey = _nonMemberPresenterTypeKey
            ?? _contentTypeService?.Get(NonMemberPresenterAlias)?.Key
            ?? throw new InvalidOperationException($"Could not find content type '{NonMemberPresenterAlias}'.");

        var publishedBlocks = Array.Empty<BlockItemData>();
        if (!string.IsNullOrWhiteSpace(publishedPresenters) && presenters.Any(NeedsPublishedImage))
        {
            publishedBlocks = ReadPublishedBlocks(publishedPresenters);
            if (publishedBlocks == null)
            {
                return null;
            }
        }

        var blocks = presenters.Select(presenter =>
        {
            var (contentTypeKey, key, values) = presenter switch
            {
                MemberPresenter member => (
                    presenterPickerTypeKey,
                    BuildBlockKey(presentationKey, member.MemberKey.ToString("N")),
                    new[] { Value("member", new GuidUdi(Constants.UdiEntityType.Member, member.MemberKey).ToString()) }),
                ExternalPresenter speaker => ExternalBlock(speaker)
            };

            return new { key, contentData = new { contentTypeKey, key, values } };
        }).ToList();

        var payload = new
        {
            contentData = blocks.Select(block => block.contentData).ToList(),
            settingsData = Array.Empty<object>(),
            expose = blocks.Select(block => new
            {
                contentKey = block.key,
                culture = (string?)null,
                segment = (string?)null
            }).ToList(),
            Layout = new Dictionary<string, object>
            {
                ["Umbraco.BlockList"] = blocks.Select(block => new
                {
                    contentKey = block.key,
                    contentUdi = (string?)null,
                    settingsKey = (Guid?)null,
                    settingsUdi = (string?)null
                }).ToList()
            }
        };

        return JsonSerializer.Serialize(payload);

        (Guid ContentTypeKey, Guid Key, object[] Values) ExternalBlock(ExternalPresenter speaker)
        {
            var identity = string.IsNullOrWhiteSpace(speaker.SessionizeSpeakerId) ? speaker.Name : speaker.SessionizeSpeakerId;
            var key = BuildBlockKey(presentationKey, identity);
            object image = speaker.ProfileImageUdi ?? string.Empty;
            if (NeedsPublishedImage(speaker))
            {
                var block = publishedBlocks.FirstOrDefault(item => item.Key == key && item.ContentTypeKey == nonMemberPresenterTypeKey);
                image = block?.Values.FirstOrDefault(value => value.Alias == "profileImage")?.Value ?? string.Empty;
            }

            return (nonMemberPresenterTypeKey, key, [Value("presenterName", speaker.Name), Value("profileImage", image)]);
        }
    }

    private sealed record PublishedPresenters(BlockItemData[] ContentData);

    private static BlockItemData[]? ReadPublishedBlocks(string json)
    {
        BlockItemData[]? blocks;
        try
        {
            blocks = JsonSerializer.Deserialize<PublishedPresenters>(json, JsonSerializerOptions.Web)?.ContentData;
        }
        catch (JsonException)
        {
            return null;
        }

        if (blocks == null)
        {
            return null;
        }

        foreach (var block in blocks)
        {
            if (block == null || block.Key == Guid.Empty || block.ContentTypeKey == Guid.Empty)
            {
                return null;
            }

            if (block.Values is not { Count: > 0 } || block.Values.Any(value => string.IsNullOrWhiteSpace(value?.Alias)))
            {
                return null;
            }
        }

        return blocks;
    }

    private static bool NeedsPublishedImage(ImportedPresenter presenter) =>
        presenter is ExternalPresenter speaker &&
        !string.IsNullOrWhiteSpace(speaker.SessionizeSpeakerId) &&
        string.IsNullOrWhiteSpace(speaker.ProfileImageUdi) &&
        (speaker.SpeakerDetailsMissing || !string.IsNullOrWhiteSpace(speaker.ProfileImageUrl));

    private static object Value(string alias, object value) => new
    {
        alias,
        culture = (string?)null,
        editorAlias = (string?)null,
        segment = (string?)null,
        value
    };

    private static Guid BuildBlockKey(Guid presentationKey, string presenterIdentity)
    {
        var identity = $"{presentationKey:N}\n{presenterIdentity}";
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(identity));
        return new Guid(hash.AsSpan(0, 16));
    }
}
