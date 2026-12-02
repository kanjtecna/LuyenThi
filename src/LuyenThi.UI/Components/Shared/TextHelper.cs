namespace LuyenThi.UI.Components.Shared;

public static class TextHelper
{
    public static string Initials(string name)
        => string.Concat(name.Split(' ', StringSplitOptions.RemoveEmptyEntries).TakeLast(2).Select(part => char.ToUpperInvariant(part[0])));
}
