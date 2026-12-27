namespace Photon.Core.Tools;

public enum TimezoneStatus
{
    /// <summary>The file has no offset yet; the block's offset will be added.</summary>
    Added,
    Same,
    Different,
}

public sealed class TimezoneBlock
{
    public TimeSpan Offset { get; set; }
    public List<int> Items { get; } = [];

    /// <summary>Free slot for the UI object that shows this block.</summary>
    public object? Tag { get; set; }
}

/// <summary>
/// Splits an ordered list of files into consecutive blocks that share one UTC offset. Files are identified
/// by their index. The first block always exists, and every block contains at least one file.
/// </summary>
public sealed class TimezoneBlocks
{
    private readonly IReadOnlyList<TimeSpan?> _stored;
    private int[] _blockIndex = [];

    public TimezoneBlocks(IReadOnlyList<TimeSpan?> stored, TimeSpan fallback)
    {
        _stored = stored;
        if (stored.Count == 0) return;

        var first = stored.FirstOrDefault(o => o is not null) ?? fallback;
        var current = new TimezoneBlock { Offset = first };
        Blocks.Add(current);
        for (var i = 0; i < stored.Count; i++)
        {
            if (stored[i] is { } offset && offset != current.Offset)
            {
                current = new TimezoneBlock { Offset = offset };
                Blocks.Add(current);
            }

            current.Items.Add(i);
        }

        Reindex();
    }

    public List<TimezoneBlock> Blocks { get; } = [];

    private void Reindex()
    {
        _blockIndex = new int[_stored.Count];
        for (var b = 0; b < Blocks.Count; b++)
            foreach (var i in Blocks[b].Items) _blockIndex[i] = b;
    }

    public TimezoneBlock BlockOf(int item) => Blocks[_blockIndex[item]];

    public TimeSpan OffsetOf(int item) => BlockOf(item).Offset;

    public bool IsFirstInBlock(int item) => BlockOf(item).Items[0] == item;

    public TimezoneStatus StatusOf(int item) => _stored[item] switch
    {
        null => TimezoneStatus.Added,
        { } o when o == OffsetOf(item) => TimezoneStatus.Same,
        _ => TimezoneStatus.Different,
    };

    public bool CanSplit(int item) => !IsFirstInBlock(item);

    public bool CanMoveToNext(int item) => !IsFirstInBlock(item) && Blocks.IndexOf(BlockOf(item)) < Blocks.Count - 1;

    public bool CanMoveFirstBlockToNext(int item) => Blocks.Count > 1 && Blocks[0].Items[0] == item;

    public bool CanDelete(TimezoneBlock block) => Blocks.IndexOf(block) > 0;

    /// <summary>Starts a new block at this file, keeping the offset of the block it came from.</summary>
    public bool Split(int item)
    {
        if (!CanSplit(item)) return false;
        var block = BlockOf(item);
        var at = block.Items.IndexOf(item);
        var created = new TimezoneBlock { Offset = block.Offset };
        created.Items.AddRange(block.Items.Skip(at));
        block.Items.RemoveRange(at, block.Items.Count - at);
        Blocks.Insert(Blocks.IndexOf(block) + 1, created);
        Reindex();
        return true;
    }

    /// <summary>Moves this file and the rest of its block to the start of the next block.</summary>
    public bool MoveToNext(int item)
    {
        if (!CanMoveToNext(item)) return false;
        var block = BlockOf(item);
        var next = Blocks[Blocks.IndexOf(block) + 1];
        var at = block.Items.IndexOf(item);
        next.Items.InsertRange(0, block.Items.Skip(at));
        block.Items.RemoveRange(at, block.Items.Count - at);
        Reindex();
        return true;
    }

    public bool MoveFirstBlockToNext(int item)
    {
        if (!CanMoveFirstBlockToNext(item)) return false;
        Blocks[1].Items.InsertRange(0, Blocks[0].Items);
        Blocks.RemoveAt(0);
        Reindex();
        return true;
    }

    /// <summary>Merges the block into the previous one.</summary>
    public bool Delete(TimezoneBlock block)
    {
        if (!CanDelete(block)) return false;
        Blocks[Blocks.IndexOf(block) - 1].Items.AddRange(block.Items);
        Blocks.Remove(block);
        Reindex();
        return true;
    }

    public IEnumerable<int> Changed(Func<int, bool> canWrite) =>
        Enumerable.Range(0, _stored.Count).Where(i => canWrite(i) && StatusOf(i) != TimezoneStatus.Same);
}
