using System;
using System.Collections.Generic;
using System.Linq;
using SGFDevs.ViewModels;
using Umbraco.Cms.Core;

namespace SGFDevs.Controllers;

internal sealed class ProfilePicker
{
    private readonly Guid[] stored;
    private readonly HashSet<Guid> allowed;

    public ProfilePicker(string? value, ProfileOption[] options)
    {
        stored = DocumentKeys(value).Distinct().ToArray();
        allowed = options.Select(option => option.Key).ToHashSet();
        Visible = stored.Where(allowed.Contains).ToArray();
    }

    public Guid[] Visible { get; }

    public bool MatchesOriginal(Guid[] original) =>
        original.Length == Visible.Length && Visible.ToHashSet().SetEquals(original);

    public string? Update(Guid[] selected)
    {
        var selection = selected.ToHashSet();
        if (selection.Count != selected.Length || !selection.IsSubsetOf(allowed))
        {
            return null;
        }

        if (selection.SetEquals(Visible))
        {
            return Format(stored);
        }

        var remaining = new Queue<Guid>(selected);
        var merged = new List<Guid>();
        foreach (var key in stored)
        {
            if (!allowed.Contains(key))
            {
                merged.Add(key);
            }
            else if (selection.Contains(key))
            {
                merged.Add(remaining.Dequeue());
            }
        }

        merged.AddRange(remaining);
        return Format(merged);
    }

    private static string Format(IEnumerable<Guid> keys) =>
        string.Join(",", keys.Select(key => new GuidUdi(Constants.UdiEntityType.Document, key)));

    private static IEnumerable<Guid> DocumentKeys(string? stored)
    {
        if (string.IsNullOrWhiteSpace(stored))
        {
            yield break;
        }

        foreach (var value in stored.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var parsed = UdiParser.TryParse(value, out var udi);
            if (!parsed || udi is not GuidUdi document)
            {
                continue;
            }

            if (document.EntityType == Constants.UdiEntityType.Document && document.Guid != Guid.Empty)
            {
                yield return document.Guid;
            }
        }
    }
}
