namespace ShoeDesigner.Data;

public abstract class CatalogItem
{
    public string Code { get; set; } = "";
    public string Name { get; set; } = "";
    public string Image { get; set; } = "";
    public string Description { get; set; } = "";
    public int ReleaseYear { get; set; }
}
public interface IColored { string Color { get; set; } }
public class Sole : CatalogItem, IColored { public string Color { get; set; } = ""; }
public class Laces : CatalogItem, IColored { public string Color { get; set; } = ""; }
public class FabricTypeStructure : CatalogItem { }
public class Decoration : CatalogItem { }

public enum Role { Admin, User }
public class User
{
    public Guid Id { get; set; }
    public string Username { get; set; } = "";
    public string PasswordHash { get; set; } = "";
    public Role Role { get; set; }
}

public class ShoeVisualization
{
    public string Code { get; set; } = "";
    public string Image { get; set; } = "";
    public int Size { get; set; }
    public string Gender { get; set; } = "";
    public string Color { get; set; } = "";
    public List<string> ColorParts { get; set; } = [];
    public string SoleCode { get; set; } = "";
    public string FabricCode { get; set; } = "";
    public string LaceCode { get; set; } = "";
    public string? DecorationCode { get; set; }
    public string CreatedBy { get; set; } = "";
    public DateTime CreatedAtUtc { get; set; }
}
