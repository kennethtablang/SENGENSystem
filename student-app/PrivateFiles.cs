using Android.Content;
using Android.Database;
using Android.OS;
using Android.Provider;
using AFile = Java.IO.File;
using AUri = Android.Net.Uri;

namespace SenGen.StudentApp;

/// <summary>
/// Hands one private file at a time to another app: the camera writes a photo through it, and a
/// viewer reads an opened document. Not exported, so only an app given a file's address can use it.
/// </summary>
[ContentProvider([Authority], Name = "ph.sengen.student.PrivateFiles", Exported = false, GrantUriPermissions = true)]
public class PrivateFiles : ContentProvider
{
    private const string Authority = "ph.sengen.student.files";

    private static AFile Folder(Context context)
    {
        var folder = new AFile(context.CacheDir, "shared");
        folder.Mkdirs();
        return folder;
    }

    /// <summary>A new empty place for a file, and the address that lets another app reach it.</summary>
    public static (AFile File, AUri Uri) Create(Context context, string name)
    {
        var safe = string.Concat(name.Select(c => char.IsAsciiLetterOrDigit(c) || c is '.' or '-' or '_' ? c : '-')).Replace("..", ".").TrimStart('.');
        var file = new AFile(Folder(context), $"{Guid.NewGuid():N}_{(safe.Length == 0 ? "file" : safe)}");
        return (file, AUri.Parse($"content://{Authority}/{file.Name}")!);
    }

    /// <summary>Opened documents can hold personal data, so they are not kept between runs.</summary>
    public static void Clear(Context context)
    {
        foreach (var file in Folder(context).ListFiles() ?? []) file.Delete();
    }

    private AFile Find(AUri uri)
    {
        var name = uri.LastPathSegment ?? "";
        var folder = Folder(Context!);
        var file = new AFile(folder, name);
        // Only files directly in the shared folder: no "../" out of it.
        if (name.Length == 0 || name.Contains('/') || name.Contains("..") || file.CanonicalFile.Parent != folder.CanonicalPath)
        {
            throw new Java.IO.FileNotFoundException(name);
        }
        return file;
    }

    public override bool OnCreate() => true;

    public override ParcelFileDescriptor? OpenFile(AUri uri, string mode) =>
        ParcelFileDescriptor.Open(Find(uri), ParcelFileDescriptor.ParseMode(mode));

    public override string? GetType(AUri uri) =>
        Android.Webkit.MimeTypeMap.Singleton!.GetMimeTypeFromExtension(
            System.IO.Path.GetExtension(uri.LastPathSegment ?? "").TrimStart('.').ToLowerInvariant()) ?? "application/octet-stream";

    public override ICursor? Query(AUri uri, string[]? projection, string? selection, string[]? selectionArgs, string? sortOrder)
    {
        var file = Find(uri);
        var columns = projection ?? [IOpenableColumns.DisplayName, IOpenableColumns.Size];
        var cursor = new MatrixCursor(columns, 1);
        var row = cursor.NewRow()!;
        foreach (var column in columns)
        {
            if (column == IOpenableColumns.DisplayName) row.Add(new Java.Lang.String(file.Name[(file.Name.IndexOf('_') + 1)..]));
            else if (column == IOpenableColumns.Size) row.Add(Java.Lang.Long.ValueOf(file.Length()));
            else row.Add((Java.Lang.Object?)null);
        }
        return cursor;
    }

    public override AUri? Insert(AUri uri, ContentValues? values) => null;

    public override int Delete(AUri uri, string? selection, string[]? selectionArgs) => 0;

    public override int Update(AUri uri, ContentValues? values, string? selection, string[]? selectionArgs) => 0;
}
