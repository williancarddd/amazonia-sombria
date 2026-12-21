namespace AmazoniaSombria.Core.Session;

/// <summary>
/// The save file could not be opened, read or written for a reason other than corruption: it is locked by another
/// process, the folder is not writable, or the disk failed. Unlike a corrupted file (which the repository quarantines and
/// replaces, V29), the file is left untouched so no progress is lost; callers show a message instead of crashing.
/// </summary>
public sealed class SaveStorageException : IOException
{
    public SaveStorageException(string message)
        : base(message)
    {
    }

    public SaveStorageException(string message, Exception innerException)
        : base(message, innerException)
    {
    }

    public SaveStorageException()
    {
    }
}
