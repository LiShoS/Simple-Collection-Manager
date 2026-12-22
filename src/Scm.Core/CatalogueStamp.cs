namespace Scm.Core;
// Sequence numbers identify replies. This also detects a commit followed
// by an exception before the host was able to issue the next reply.
public sealed class CatalogueStamp(Library database, Preferences preferences)
{
    public long Revision { get; } = database.Revision;

    public bool SameDatabase(Library current) => ReferenceEquals(database, current);
    public bool IsCurrent(Library current, Preferences settings) => SameDatabase(current) && Revision == current.Revision && ReferenceEquals(preferences, settings);
}
