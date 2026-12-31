namespace ACInputTrace.Viewer.Presentation;

/// <summary>A named group above consecutive candidate columns, excluding the two frozen lap columns.</summary>
public sealed record SectionHeaderSpan(SectionGroupLabel Group, int StartColumn, int ColumnCount)
{
    public static IReadOnlyList<SectionHeaderSpan> Create(IReadOnlyList<SectionGroupLabel?> groups)
    {
        var spans = new List<SectionHeaderSpan>();
        for (var index = 0; index < groups.Count;)
        {
            var first = index++;
            var group = groups[first];
            if (group is null) continue;
            while (index < groups.Count && groups[index] == group)
                index++;
            spans.Add(new(group, first, index - first));
        }
        return spans.AsReadOnly();
    }
}
