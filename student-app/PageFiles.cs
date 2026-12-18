using System.Collections.Concurrent;
using System.Text.Json;
using Android.Content;
using Android.Provider;
using AFile = Java.IO.File;
using AUri = Android.Net.Uri;

namespace SenGen.StudentApp;

/// <summary>
/// Files the pages produce (DTR, resume, certificates). A web view cannot save those by itself, so
/// the page sends them over in pieces: start, chunk…, end.
/// </summary>
internal sealed class PageFiles(MainActivity activity)
{
    private sealed record Incoming(string Name, string Type, bool OpenOnly, AFile File, AUri Uri, FileStream Stream);

    private readonly ConcurrentDictionary<string, Incoming> _incoming = new();

    public string Start(string json)
    {
        using var doc = JsonDocument.Parse(json);
        var name = doc.RootElement.GetProperty("name").GetString() is { Length: > 0 } n ? n : "document";
        var type = doc.RootElement.GetProperty("type").GetString() is { Length: > 0 } t ? t : "application/octet-stream";
        var openOnly = doc.RootElement.GetProperty("open").GetBoolean();
        var (file, uri) = PrivateFiles.Create(activity, name);
        var id = Guid.NewGuid().ToString("N");
        _incoming[id] = new Incoming(name, type, openOnly, file, uri, System.IO.File.Create(file.AbsolutePath));
        return id;
    }

    public string Chunk(string argument)
    {
        var bar = argument.IndexOf('|');
        if (bar < 0 || !_incoming.TryGetValue(argument[..bar], out var file)) return "unknown";
        file.Stream.Write(Convert.FromBase64String(argument[(bar + 1)..]));
        return "ok";
    }

    public string End(string id)
    {
        if (!_incoming.TryRemove(id, out var file)) return "unknown";
        file.Stream.Dispose();
        var uri = file.Uri;
        if (!file.OpenOnly)
        {
            uri = SaveToDownloads(file);
            file.File.Delete();
            activity.Toast($"Saved to Downloads/SEN-GEN: {file.Name}");
        }
        activity.RunOnUiThread(() => activity.OpenDocument(uri, file.Type));
        return "ok";
    }

    private AUri SaveToDownloads(Incoming file)
    {
        var resolver = activity.ContentResolver!;
        var values = new ContentValues();
        values.Put(MediaStore.IMediaColumns.DisplayName, file.Name);
        values.Put(MediaStore.IMediaColumns.MimeType, file.Type);
        values.Put(MediaStore.IMediaColumns.RelativePath, $"{Android.OS.Environment.DirectoryDownloads}/SEN-GEN");
        values.Put(MediaStore.IMediaColumns.IsPending, 1);
        var uri = resolver.Insert(MediaStore.Downloads.ExternalContentUri, values)
            ?? throw new IOException("The phone did not accept the file.");
        using (var target = resolver.OpenOutputStream(uri)!)
        using (var source = System.IO.File.OpenRead(file.File.AbsolutePath))
        {
            source.CopyTo(target);
        }
        var done = new ContentValues();
        done.Put(MediaStore.IMediaColumns.IsPending, 0);
        resolver.Update(uri, done, null, null);
        return uri;
    }
}
