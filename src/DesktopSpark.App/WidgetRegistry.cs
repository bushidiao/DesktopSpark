using System.IO;
using System.Reflection;
using System.Runtime.Loader;
using System.Windows;
using System.Windows.Controls;
using DesktopSpark.Widgets;

namespace DesktopSpark.App;

/// <summary>
/// One loaded widget plugin: metadata taken from its <see cref="ISparkWidget"/> implementation,
/// the DLL it was loaded from, and a view factory that degrades gracefully when a plugin throws.
/// </summary>
public sealed class WidgetDescriptor
{
    private readonly ISparkWidget _widget;

    internal WidgetDescriptor(ISparkWidget widget, string sourcePath)
    {
        _widget = widget;
        Id = widget.Id;
        DisplayName = widget.DisplayName;
        PreferredAspect = widget.PreferredAspect;
        Settings = widget.Settings;
        SourcePath = sourcePath;
    }

    /// <summary>Stable widget id (matches the placement's widgetId in config.json).</summary>
    public string Id { get; }

    /// <summary>Human-readable name shown in the settings GUI.</summary>
    public string DisplayName { get; }

    /// <summary>Along-edge size divided by band-thickness size (see <see cref="ISparkWidget.PreferredAspect"/>).</summary>
    public double PreferredAspect { get; }

    /// <summary>Settings the widget declares for its editor GUI.</summary>
    public IReadOnlyList<WidgetSetting> Settings { get; }

    /// <summary>Full path of the DLL this widget was loaded from.</summary>
    public string SourcePath { get; }

    /// <summary>
    /// Builds the widget view for one placement; a plugin throwing in CreateView degrades to an
    /// empty element instead of crashing the overlay.
    /// </summary>
    public FrameworkElement CreateView(WidgetContext context)
    {
        try
        {
            return _widget.CreateView(context);
        }
        catch
        {
            return new Grid();
        }
    }
}

/// <summary>
/// Registry of widget plugin DLLs found in <see cref="WidgetDirectory"/>. Scanned at startup and
/// after imports; each DLL gets its own collectible <see cref="AssemblyLoadContext"/> so replaced
/// plugins can be unloaded. All calls happen on the UI thread; no locking needed.
/// </summary>
public static class WidgetRegistry
{
    /// <summary>Plugin directory: %APPDATA%\DesktopSpark\widgets.</summary>
    public static string WidgetDirectory => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "DesktopSpark", "widgets");

    /// <summary>Registered widgets, sorted by display name (case-insensitive) then id.</summary>
    public static IReadOnlyList<WidgetDescriptor> Widgets => _widgets;

    private static List<WidgetDescriptor> _widgets = new();

    private static readonly List<AssemblyLoadContext> _contexts = new();

    /// <summary>Raised after a registry reload so listeners can refresh their views.</summary>
    public static event Action? Changed;

    /// <summary>
    /// Unloads every previously loaded plugin and rescans <see cref="WidgetDirectory"/> in
    /// filename order. Broken DLLs are skipped silently; never throws.
    /// </summary>
    public static void LoadAll()
    {
        try
        {
            UnloadAll();
            _widgets = new List<WidgetDescriptor>();

            string[] dlls;
            try
            {
                dlls = Directory.Exists(WidgetDirectory) ? Directory.GetFiles(WidgetDirectory, "*.dll") : Array.Empty<string>();
            }
            catch (IOException)
            {
                dlls = Array.Empty<string>();
            }

            Array.Sort(dlls, StringComparer.OrdinalIgnoreCase);
            foreach (string dll in dlls)
            {
                try
                {
                    LoadFrom(dll);
                }
                catch
                {
                    // a broken plugin DLL must never take the app down
                }
            }

            _widgets = _widgets
                .OrderBy(w => w.DisplayName, StringComparer.OrdinalIgnoreCase)
                .ThenBy(w => w.Id, StringComparer.OrdinalIgnoreCase)
                .ToList();
        }
        finally
        {
            Changed?.Invoke();
        }
    }

    /// <summary>Finds a widget by id (case-insensitive); null when unregistered.</summary>
    public static WidgetDescriptor? Find(string? id)
    {
        if (string.IsNullOrWhiteSpace(id))
        {
            return null;
        }

        return _widgets.FirstOrDefault(w => string.Equals(w.Id, id.Trim(), StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>
    /// Validates a DLL (at least one instantiable <see cref="ISparkWidget"/> with a non-blank id),
    /// copies it into <see cref="WidgetDirectory"/> and reloads the registry. Returns false with a
    /// user-readable Chinese message in <paramref name="error"/> on any failure.
    /// </summary>
    public static bool TryImport(string dllPath, out string error)
    {
        error = "";
        try
        {
            if (string.IsNullOrWhiteSpace(dllPath) || !File.Exists(dllPath))
            {
                error = "文件不存在：" + dllPath;
                return false;
            }

            if (!string.Equals(Path.GetExtension(dllPath), ".dll", StringComparison.OrdinalIgnoreCase))
            {
                error = "只支持 .dll 格式的小组件插件文件。";
                return false;
            }

            string? validatedId = Validate(dllPath);
            if (validatedId is null)
            {
                error = "不是有效的 DesktopSpark 小组件 DLL（未找到可实例化且 Id 非空的 ISparkWidget 实现）。";
                return false;
            }

            Directory.CreateDirectory(WidgetDirectory);
            string source = Path.GetFullPath(dllPath);
            string target = Path.GetFullPath(Path.Combine(WidgetDirectory, Path.GetFileName(dllPath)));
            if (!string.Equals(source, target, StringComparison.OrdinalIgnoreCase))
            {
                try
                {
                    File.Copy(source, target, overwrite: true);
                }
                catch (IOException)
                {
                    // The old copy may still be locked by a loaded plugin context: unload and retry once.
                    UnloadAll();
                    GC.Collect();
                    GC.WaitForPendingFinalizers();
                    try
                    {
                        File.Copy(source, target, overwrite: true);
                    }
                    catch (Exception ex)
                    {
                        error = "导入失败：无法覆盖旧插件文件（可能仍被占用），请重启 DesktopSpark 后再导入。" + Environment.NewLine + ex.Message;
                        return false;
                    }
                }
            }

            LoadAll();
            if (Find(validatedId) is null)
            {
                error = "导入成功但加载失败，请检查该 DLL 是否有效。";
                return false;
            }

            return true;
        }
        catch (Exception ex)
        {
            error = "导入失败：" + ex.Message;
            return false;
        }
    }

    /// <summary>Drops every loaded plugin context and forces collection so file locks are released.</summary>
    private static void UnloadAll()
    {
        foreach (AssemblyLoadContext context in _contexts)
        {
            context.Unload();
        }

        _contexts.Clear();
    }

    /// <summary>Loads one plugin DLL into a fresh collectible context and registers its widgets.</summary>
    private static void LoadFrom(string dllPath)
    {
        var context = new PluginLoadContext(dllPath);
        _contexts.Add(context);
        Assembly assembly = context.LoadFromAssemblyPath(dllPath);

        foreach (Type type in GetWidgetTypes(assembly))
        {
            if (!type.IsClass || type.IsAbstract || !typeof(ISparkWidget).IsAssignableFrom(type))
            {
                continue;
            }

            if (type.GetConstructor(Type.EmptyTypes) is null)
            {
                continue;
            }

            object? instance;
            try
            {
                instance = Activator.CreateInstance(type);
            }
            catch
            {
                continue; // constructor threw: skip this widget, keep the rest of the DLL
            }

            if (instance is not ISparkWidget widget || string.IsNullOrWhiteSpace(widget.Id))
            {
                continue;
            }

            // first loader wins on duplicate ids (case-insensitive)
            if (_widgets.Any(w => string.Equals(w.Id, widget.Id, StringComparison.OrdinalIgnoreCase)))
            {
                continue;
            }

            _widgets.Add(new WidgetDescriptor(widget, dllPath));
        }
    }

    /// <summary>
    /// Validates a candidate DLL on a throwaway context: returns the first non-blank widget id
    /// found, or null when the DLL holds no instantiable <see cref="ISparkWidget"/>.
    /// </summary>
    private static string? Validate(string dllPath)
    {
        var context = new PluginLoadContext(dllPath);
        try
        {
            Assembly assembly = context.LoadFromAssemblyPath(dllPath);
            foreach (Type type in GetWidgetTypes(assembly))
            {
                if (!type.IsClass || type.IsAbstract || !typeof(ISparkWidget).IsAssignableFrom(type))
                {
                    continue;
                }

                if (type.GetConstructor(Type.EmptyTypes) is null)
                {
                    continue;
                }

                object? instance;
                try
                {
                    instance = Activator.CreateInstance(type);
                }
                catch
                {
                    continue;
                }

                if (instance is ISparkWidget widget && !string.IsNullOrWhiteSpace(widget.Id))
                {
                    return widget.Id;
                }
            }
        }
        catch
        {
            return null;
        }
        finally
        {
            context.Unload();
        }

        return null;
    }

    private static IEnumerable<Type> GetWidgetTypes(Assembly assembly)
    {
        try
        {
            return assembly.GetTypes();
        }
        catch (ReflectionTypeLoadException ex)
        {
            return ex.Types.Where(t => t is not null).Select(t => t!);
        }
    }

    /// <summary>
    /// Collectible context for one plugin DLL: resolves same-directory dependencies, keeps the
    /// contract assembly shared with the host so plugin types stay identical to host types.
    /// </summary>
    private sealed class PluginLoadContext : AssemblyLoadContext
    {
        private readonly AssemblyDependencyResolver _resolver;

        public PluginLoadContext(string pluginPath) : base(isCollectible: true)
        {
            _resolver = new AssemblyDependencyResolver(pluginPath);
        }

        protected override Assembly? Load(AssemblyName assemblyName)
        {
            if (string.Equals(assemblyName.Name, typeof(ISparkWidget).Assembly.GetName().Name, StringComparison.OrdinalIgnoreCase))
            {
                return typeof(ISparkWidget).Assembly; // default context: type identity with the host
            }

            string? path = _resolver.ResolveAssemblyToPath(assemblyName);
            return path is null ? null : LoadFromAssemblyPath(path);
        }

        protected override IntPtr LoadUnmanagedDll(string unmanagedDllName)
        {
            string? path = _resolver.ResolveUnmanagedDllToPath(unmanagedDllName);
            return path is null ? IntPtr.Zero : LoadUnmanagedDllFromPath(path);
        }
    }
}