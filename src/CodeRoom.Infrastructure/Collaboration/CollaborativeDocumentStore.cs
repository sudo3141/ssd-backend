using System.Collections.Concurrent;
using CodeRoom.Domain.Entities;
using CodeRoom.Domain.Exceptions;
using CodeRoom.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace CodeRoom.Infrastructure.Collaboration;

/// <summary>What a client needs to start editing a file.</summary>
/// <param name="Generation">Send it back with every update; a mismatch means the file was reset.</param>
/// <param name="Content">The file's text, used to seed the document when <paramref name="Updates"/> is empty.</param>
/// <param name="Updates">The Yjs log to apply in order (may start with a compacted state).</param>
/// <param name="LastSeq">Seq of the last entry; later updates arrive with higher seqs.</param>
public sealed record OpenedDocument(Guid FileId, int Generation, string Content, IReadOnlyList<byte[]> Updates, long LastSeq);

/// <summary>Result of appending an update. <c>Seq</c> is null when the client's generation is stale.</summary>
public sealed record AppendResult(long? Seq, bool RequestCompaction);

/// <summary>
/// Server side of real-time editing (spec FR10, issues #11 #23 #34). For each open file it keeps the
/// Yjs update log in memory and writes it to the database in the background (<see cref="DocumentFlushService"/>).
///
/// The server never interprets Yjs data: it orders updates (seq), stores them, and serves them to
/// (re)connecting clients. To keep the log short, it periodically asks an editor to send the merged
/// state plus the plain text (compaction), which also keeps <see cref="RoomFile.Content"/> current.
///
/// Every operation on a file runs under that file's lock, so appends, compactions, flushes and resets
/// never interleave.
/// </summary>
public sealed class CollaborativeDocumentStore(
    IServiceScopeFactory scopes,
    TimeProvider time,
    ILogger<CollaborativeDocumentStore> logger)
{
    /// <summary>Ask for compaction once the log has this many entries...</summary>
    private const int CompactAfterUpdates = 200;

    /// <summary>...or when the text in the database is older than this while the file is being edited.</summary>
    private static readonly TimeSpan CompactAfterTime = TimeSpan.FromSeconds(60);

    /// <summary>Do not ask again while an earlier request may still be answered.</summary>
    private static readonly TimeSpan CompactionRequestCooldown = TimeSpan.FromSeconds(30);

    /// <summary>Documents nobody touched for this long (and fully saved) are dropped from memory.</summary>
    private static readonly TimeSpan IdleEviction = TimeSpan.FromMinutes(5);

    private readonly ConcurrentDictionary<Guid, Doc> _docs = new();

    private sealed class Doc(Guid fileId)
    {
        public Guid FileId { get; } = fileId;
        public SemaphoreSlim Lock { get; } = new(1, 1);
        public bool Loaded { get; set; }
        public bool Evicted { get; set; }

        public Guid RoomId { get; set; }
        public int Generation { get; set; }
        public string Content { get; set; } = string.Empty;
        public List<(long Seq, byte[] Data)> Log { get; } = [];
        public long LastSeq { get; set; }

        /// <summary>Entries appended since the last flush.</summary>
        public List<(long Seq, byte[] Data)> Pending { get; } = [];

        /// <summary>The log was compacted: the database rows must be replaced, and the text saved.</summary>
        public bool NeedsRewrite { get; set; }

        public DateTimeOffset LastAccess { get; set; }
        public DateTimeOffset LastCompaction { get; set; }
        public DateTimeOffset? CompactionRequestedAt { get; set; }

        public bool IsDirty => Pending.Count > 0 || NeedsRewrite;
    }

    public Task<OpenedDocument> OpenAsync(Guid roomId, Guid fileId, CancellationToken ct = default) =>
        WithDocAsync(fileId, async doc =>
        {
            await EnsureLoadedAsync(doc, ct);
            if (doc.RoomId != roomId)
                throw NotFoundException.For<RoomFile>(fileId);

            return new OpenedDocument(fileId, doc.Generation, doc.Content, doc.Log.Select(e => e.Data).ToList(), doc.LastSeq);
        });

    /// <summary>
    /// Adds an update to the log and runs <paramref name="broadcast"/> with its seq while still holding the
    /// file's lock, so every client receives the file's updates in seq order.
    /// </summary>
    public Task<AppendResult> AppendAsync(Guid roomId, Guid fileId, int generation, byte[] update,
        Func<long, Task> broadcast, CancellationToken ct = default) =>
        WithDocAsync(fileId, async doc =>
        {
            await EnsureLoadedAsync(doc, ct);
            if (doc.RoomId != roomId)
                throw NotFoundException.For<RoomFile>(fileId);
            if (generation != doc.Generation)
                return new AppendResult(null, false);

            var seq = ++doc.LastSeq;
            doc.Log.Add((seq, update));
            doc.Pending.Add((seq, update));

            await broadcast(seq);

            var now = time.GetUtcNow();
            var wantsCompaction =
                (doc.Log.Count >= CompactAfterUpdates || now - doc.LastCompaction >= CompactAfterTime) &&
                (doc.CompactionRequestedAt is null || now - doc.CompactionRequestedAt >= CompactionRequestCooldown);
            if (wantsCompaction)
                doc.CompactionRequestedAt = now;

            return new AppendResult(seq, wantsCompaction);
        });

    /// <summary>
    /// Replaces every log entry up to <paramref name="upToSeq"/> with <paramref name="state"/> (the merged
    /// Yjs state from a client that has applied all of them) and records the document's plain text.
    /// Later entries are kept; applying an update twice is harmless in Yjs, so this is always safe.
    /// </summary>
    public Task<bool> CompactAsync(Guid roomId, Guid fileId, int generation, long upToSeq, byte[] state, string text,
        CancellationToken ct = default) =>
        WithDocAsync(fileId, async doc =>
        {
            await EnsureLoadedAsync(doc, ct);
            if (doc.RoomId != roomId)
                throw NotFoundException.For<RoomFile>(fileId);
            if (generation != doc.Generation || upToSeq > doc.LastSeq || upToSeq <= 0)
                return false;

            var kept = doc.Log.Where(e => e.Seq > upToSeq).ToList();
            doc.Log.Clear();
            doc.Log.Add((upToSeq, state));
            doc.Log.AddRange(kept);

            doc.Content = text;
            doc.NeedsRewrite = true;
            doc.Pending.Clear(); // the rewrite stores the whole log
            doc.LastCompaction = time.GetUtcNow();
            doc.CompactionRequestedAt = null;
            return true;
        });

    /// <summary>
    /// Replaces the document from outside the editor (REST save, snapshot restore): saves the new text,
    /// clears the log and bumps the generation. Returns the new generation; clients must reload the file.
    /// </summary>
    public Task<int> ResetAsync(Guid fileId, string content, Guid? userId, CancellationToken ct = default) =>
        WithDocAsync(fileId, async doc =>
        {
            await using var scope = scopes.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var now = time.GetUtcNow();

            // The retrying execution strategy (EnableRetryOnFailure) requires explicit transactions to run
            // inside it, so a transient failure retries the whole unit.
            var generation = await db.Database.CreateExecutionStrategy().ExecuteAsync(async () =>
            {
                await using var tx = await db.Database.BeginTransactionAsync(ct);
                await db.RoomFileUpdates.Where(u => u.FileId == fileId).ExecuteDeleteAsync(ct);
                await db.RoomFiles.Where(f => f.Id == fileId).ExecuteUpdateAsync(s => s
                    .SetProperty(f => f.Content, content)
                    .SetProperty(f => f.DocGeneration, f => f.DocGeneration + 1)
                    .SetProperty(f => f.UpdatedAt, now)
                    .SetProperty(f => f.UpdatedById, userId), ct);
                var next = await db.RoomFiles.Where(f => f.Id == fileId).Select(f => f.DocGeneration).SingleAsync(ct);
                await tx.CommitAsync(ct);
                return next;
            });

            // Reload from the database on next use.
            doc.Evicted = true;
            _docs.TryRemove(new KeyValuePair<Guid, Doc>(fileId, doc));
            return generation;
        });

    /// <summary>Drops in-memory state for deleted files (their rows are already gone).</summary>
    public async Task ForgetAsync(IEnumerable<Guid> fileIds)
    {
        foreach (var fileId in fileIds)
        {
            if (!_docs.TryGetValue(fileId, out var doc))
                continue;
            await doc.Lock.WaitAsync();
            try
            {
                doc.Evicted = true;
                _docs.TryRemove(new KeyValuePair<Guid, Doc>(fileId, doc));
            }
            finally
            {
                doc.Lock.Release();
            }
        }
    }

    public Task ForgetRoomAsync(Guid roomId) =>
        ForgetAsync(_docs.Values.Where(d => d.Loaded && d.RoomId == roomId).Select(d => d.FileId).ToList());

    /// <summary>
    /// Writes pending updates and compactions to the database, then evicts idle documents.
    /// Called every few seconds by <see cref="DocumentFlushService"/> and once more on shutdown.
    /// </summary>
    public async Task FlushAllAsync(CancellationToken ct = default)
    {
        foreach (var doc in _docs.Values.ToList())
        {
            await doc.Lock.WaitAsync(ct);
            try
            {
                if (doc.Evicted || !doc.Loaded)
                    continue;

                if (doc.IsDirty)
                {
                    try
                    {
                        await FlushAsync(doc, ct);
                    }
                    catch (DbUpdateException e)
                    {
                        // Most likely the file was deleted meanwhile; its updates have nowhere to go.
                        logger.LogWarning(e, "Dropping unsaved updates of file {FileId}", doc.FileId);
                        doc.Evicted = true;
                        _docs.TryRemove(new KeyValuePair<Guid, Doc>(doc.FileId, doc));
                        continue;
                    }
                }

                if (time.GetUtcNow() - doc.LastAccess > IdleEviction)
                {
                    doc.Evicted = true;
                    _docs.TryRemove(new KeyValuePair<Guid, Doc>(doc.FileId, doc));
                }
            }
            finally
            {
                doc.Lock.Release();
            }
        }
    }

    private async Task FlushAsync(Doc doc, CancellationToken ct)
    {
        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var now = time.GetUtcNow();

        if (doc.NeedsRewrite)
        {
            await db.Database.CreateExecutionStrategy().ExecuteAsync(async () =>
            {
                db.ChangeTracker.Clear(); // a retry starts from a clean context
                await using var tx = await db.Database.BeginTransactionAsync(ct);
                await db.RoomFileUpdates.Where(u => u.FileId == doc.FileId).ExecuteDeleteAsync(ct);
                db.RoomFileUpdates.AddRange(doc.Log.Select(e => NewRow(doc.FileId, e, now)));
                await db.SaveChangesAsync(ct);
                await db.RoomFiles.Where(f => f.Id == doc.FileId).ExecuteUpdateAsync(s => s
                    .SetProperty(f => f.Content, doc.Content)
                    .SetProperty(f => f.UpdatedAt, now), ct);
                await tx.CommitAsync(ct);
            });
        }
        else
        {
            db.RoomFileUpdates.AddRange(doc.Pending.Select(e => NewRow(doc.FileId, e, now)));
            await db.SaveChangesAsync(ct);
        }

        doc.Pending.Clear();
        doc.NeedsRewrite = false;
    }

    private static RoomFileUpdate NewRow(Guid fileId, (long Seq, byte[] Data) entry, DateTimeOffset now) =>
        new() { FileId = fileId, Seq = entry.Seq, Data = entry.Data, CreatedAt = now };

    private async Task EnsureLoadedAsync(Doc doc, CancellationToken ct)
    {
        doc.LastAccess = time.GetUtcNow();
        if (doc.Loaded)
            return;

        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        var file = await db.RoomFiles
            .Where(f => f.Id == doc.FileId)
            .Select(f => new { f.RoomId, f.DocGeneration, f.Content, f.UpdatedAt })
            .SingleOrDefaultAsync(ct)
            ?? throw NotFoundException.For<RoomFile>(doc.FileId);

        var log = await db.RoomFileUpdates
            .Where(u => u.FileId == doc.FileId)
            .OrderBy(u => u.Seq)
            .Select(u => new { u.Seq, u.Data })
            .ToListAsync(ct);

        doc.RoomId = file.RoomId;
        doc.Generation = file.DocGeneration;
        doc.Content = file.Content;
        doc.Log.AddRange(log.Select(e => (e.Seq, e.Data)));
        doc.LastSeq = log.Count == 0 ? 0 : log[^1].Seq;
        doc.LastCompaction = time.GetUtcNow();
        doc.Loaded = true;
    }

    /// <summary>
    /// Runs <paramref name="action"/> under the file's lock. If the document was evicted while we waited,
    /// retries with a fresh one, so nothing is ever written to a discarded instance.
    /// </summary>
    private async Task<T> WithDocAsync<T>(Guid fileId, Func<Doc, Task<T>> action)
    {
        while (true)
        {
            var doc = _docs.GetOrAdd(fileId, id => new Doc(id));
            await doc.Lock.WaitAsync();
            try
            {
                if (doc.Evicted)
                    continue;

                try
                {
                    return await action(doc);
                }
                catch (NotFoundException)
                {
                    // Do not keep an empty placeholder for a file that does not exist.
                    if (!doc.Loaded)
                    {
                        doc.Evicted = true;
                        _docs.TryRemove(new KeyValuePair<Guid, Doc>(fileId, doc));
                    }
                    throw;
                }
            }
            finally
            {
                doc.Lock.Release();
            }
        }
    }
}
