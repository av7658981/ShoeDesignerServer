using System.Text.Json;
using System.Text.Json.Serialization;

namespace ShoeDesigner.Data;

public class CorruptDataException(string file, Exception? inner = null)
    : Exception($"Data file '{file}' is corrupt. It was not modified.", inner);

public interface IRepository<T>
{
    Task<List<T>> GetAllAsync();
    /// <summary>Atomic read-modify-write. If the change throws, nothing is written.</summary>
    Task<TResult> ChangeAsync<TResult>(Func<List<T>, TResult> change);
}

public class JsonRepository<T> : IRepository<T>
{
    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Converters = { new JsonStringEnumConverter() }
    };
    private readonly SemaphoreSlim _lock = new(1, 1);
    private readonly string _path;

    public JsonRepository(string dataFolder, string fileName)
    {
        Directory.CreateDirectory(dataFolder);
        _path = Path.Combine(dataFolder, fileName);
        if (!File.Exists(_path)) File.WriteAllText(_path, "[]");
    }

    public async Task<List<T>> GetAllAsync()
    {
        await _lock.WaitAsync();
        try { return await ReadAsync(); }
        finally { _lock.Release(); }
    }

    public async Task<TResult> ChangeAsync<TResult>(Func<List<T>, TResult> change)
    {
        await _lock.WaitAsync();
        try
        {
            var items = await ReadAsync();
            var result = change(items);
            var temp = _path + ".tmp";
            await File.WriteAllTextAsync(temp, JsonSerializer.Serialize(items, Options));
            File.Move(temp, _path, overwrite: true);
            return result;
        }
        finally { _lock.Release(); }
    }

    private async Task<List<T>> ReadAsync()
    {
        try
        {
            var json = await File.ReadAllTextAsync(_path);
            return JsonSerializer.Deserialize<List<T>>(json, Options) ?? throw new CorruptDataException(_path);
        }
        catch (JsonException ex) { throw new CorruptDataException(_path, ex); }
    }
}

public interface IImageStore
{
    /// <returns>Relative path, with a server-generated file name.</returns>
    Task<string> SaveAsync(string folder, byte[] content, string extension);
    Task<byte[]?> ReadAsync(string relativePath);
    void Delete(string relativePath);
}

public class FileImageStore : IImageStore
{
    private readonly string _root;

    public FileImageStore(string dataFolder)
    {
        _root = dataFolder;
        Directory.CreateDirectory(Path.Combine(_root, "Images", "Catalog"));
        Directory.CreateDirectory(Path.Combine(_root, "Images", "Visualizations"));
    }

    public async Task<string> SaveAsync(string folder, byte[] content, string extension)
    {
        var relative = $"Images/{folder}/{Guid.NewGuid():N}{extension}";
        await File.WriteAllBytesAsync(Path.Combine(_root, relative), content);
        return relative;
    }

    public async Task<byte[]?> ReadAsync(string relativePath)
    {
        var path = Path.Combine(_root, relativePath);
        return File.Exists(path) ? await File.ReadAllBytesAsync(path) : null;
    }

    public void Delete(string relativePath) => File.Delete(Path.Combine(_root, relativePath));
}
