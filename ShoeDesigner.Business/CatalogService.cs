using System.Text.RegularExpressions;
using ShoeDesigner.Data;

namespace ShoeDesigner.Business;

public record CatalogInput(string? Code, string? Name, string? Description, string? Color, int? ReleaseYear, byte[]? Image);
public record SearchQuery(string? Code, string? Name, string? Description, string? Color, int? Year, string? Q);

public interface ICatalogService<T> where T : CatalogItem
{
    Task<List<T>> SearchAsync(SearchQuery query);
    Task<T> GetAsync(string code);
    Task<T> AddAsync(CatalogInput input);
    Task<T> UpdateAsync(string code, CatalogInput input);
    Task DeleteAsync(string code);
}

public partial class CatalogService<T>(IRepository<T> repository, IImageStore images) : ICatalogService<T>
    where T : CatalogItem, new()
{
    public async Task<List<T>> SearchAsync(SearchQuery s) =>
        (await repository.GetAllAsync()).Where(i =>
        {
            var color = (i as IColored)?.Color;
            return Has(i.Code, s.Code) && Has(i.Name, s.Name) && Has(i.Description, s.Description)
                && (typeof(T).IsAssignableTo(typeof(IColored)) ? Has(color, s.Color) : true)
                && (s.Year is null || i.ReleaseYear == s.Year)
                && (string.IsNullOrEmpty(s.Q) || Has(i.Code, s.Q) || Has(i.Name, s.Q) || Has(i.Description, s.Q) || Has(color, s.Q));
        }).ToList();

    public async Task<T> GetAsync(string code) => Find(await repository.GetAllAsync(), code);

    public async Task<T> AddAsync(CatalogInput input)
    {
        var code = input.Code?.Trim() ?? "";
        if (!CodePattern().IsMatch(code) || Same(code, "search"))
            throw new ValidationException("Code must be 1 to 50 letters, digits, '-' or '_', and not 'search'.");
        var item = Apply(new T { Code = code }, input);
        var image = ImageData.From(input.Image);
        item.Image = await images.SaveAsync("Catalog", image.Content, image.Extension);
        try
        {
            return await repository.ChangeAsync(list =>
            {
                if (list.Any(i => Same(i.Code, code))) throw new DuplicateException("The code already exists.");
                list.Add(item);
                return item;
            });
        }
        catch { images.Delete(item.Image); throw; }
    }

    public async Task<T> UpdateAsync(string code, CatalogInput input)
    {
        if (!string.IsNullOrEmpty(input.Code) && !Same(input.Code, code))
            throw new ValidationException("The code cannot be changed.");
        var image = input.Image is null ? null : ImageData.From(input.Image);
        var newPath = image is null ? null : await images.SaveAsync("Catalog", image.Content, image.Extension);
        string? oldPath = null;
        try
        {
            var updated = await repository.ChangeAsync(list =>
            {
                var item = Apply(Find(list, code), input);
                if (newPath is not null) { oldPath = item.Image; item.Image = newPath; }
                return item;
            });
            if (oldPath is not null) images.Delete(oldPath);
            return updated;
        }
        catch { if (newPath is not null) images.Delete(newPath); throw; }
    }

    public async Task DeleteAsync(string code)
    {
        var image = await repository.ChangeAsync(list =>
        {
            var item = Find(list, code);
            list.Remove(item);
            return item.Image;
        });
        images.Delete(image);
    }

    private static T Apply(T item, CatalogInput input)
    {
        item.Name = Required(input.Name, "name");
        item.Description = Required(input.Description, "description");
        item.ReleaseYear = input.ReleaseYear is >= 1900 and <= 2100 ? input.ReleaseYear.Value
            : throw new ValidationException("releaseYear must be between 1900 and 2100.");
        if (item is IColored colored) colored.Color = Required(input.Color, "color");
        return item;
    }

    private static string Required(string? value, string field) =>
        string.IsNullOrWhiteSpace(value) ? throw new ValidationException($"{field} is required.") : value.Trim();

    private static T Find(List<T> list, string code) =>
        list.FirstOrDefault(i => Same(i.Code, code)) ?? throw new NotFoundException($"Item '{code}' not found.");

    private static bool Same(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

    private static bool Has(string? value, string? term) =>
        string.IsNullOrEmpty(term) || (value?.Contains(term, StringComparison.OrdinalIgnoreCase) ?? false);

    [GeneratedRegex(@"\A[A-Za-z0-9_-]{1,50}\z")]
    private static partial Regex CodePattern();
}
