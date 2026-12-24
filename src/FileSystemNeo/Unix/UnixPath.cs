namespace FileSystemNeo.Unix;

internal static class UnixPath
{
    public const string Root = "/";
    public const string Separators = "/";

    /// <param name="path">The path to resolve.</param>
    /// <param name="getCurrentDirectory">Only called if the path is relative.</param>
    public static string Resolve(string path, Func<string> getCurrentDirectory)
    {
        var absolute = path.StartsWith('/') ? path : getCurrentDirectory() + "/" + path;
        var components = new List<string>();
        foreach (var component in absolute.Split('/'))
        {
            switch (component)
            {
                case "" or ".":
                    break;
                case "..":
                    if (components.Count > 0)
                    {
                        components.RemoveAt(components.Count - 1);
                    }

                    break;
                default:
                    components.Add(component);
                    break;
            }
        }

        return "/" + string.Join('/', components);
    }

    public static (string? Root, string[] Names) Split(string path) => (
        path.StartsWith('/') ? Root : null,
        path.Split('/', StringSplitOptions.RemoveEmptyEntries).Where(name => name != ".").ToArray());

    public static string? GetParent(string path) => path == Root ? null : path[..Math.Max(1, path.LastIndexOf('/'))];

    public static string GetName(string path) => path == Root ? path : path[(path.LastIndexOf('/') + 1)..];

    public static string Combine(string directory, string name) => directory == Root ? "/" + name : directory + "/" + name;

    public static void ValidateName(string name)
    {
        if (name is "." or ".." || name.AsSpan().ContainsAny('/', '\0'))
        {
            throw new ArgumentException($"Not a valid name for a file or directory: '{name}'.", nameof(name));
        }
    }
}
