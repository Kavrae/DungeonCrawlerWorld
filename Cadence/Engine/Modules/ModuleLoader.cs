using System.Reflection;
using System.Reflection.PortableExecutable;
using System.Runtime.Loader;
using Engine.Utilities;

namespace Engine.Modules;

/// <summary>Discovers IModule&lt;TContext&gt; types in .dll files in a directory, returning a factory for each.</summary>
/// <remarks>
/// For runtime (modding) loading rather than the compile-time list built-in modules use. Every failure
/// (an assembly that won't load, a type that won't construct, a module built for another context) is
/// caught and reported via ModuleLoadResult.Failures rather than thrown -- one broken mod DLL must never
/// prevent the rest of the folder from loading, or the game from starting at all.
///
/// DLLs load in ordinal file-name order, so when two mods replace the same module the same one wins on
/// every machine. Each mod gets its own collectible load context (ModAssemblyLoadContext) -- all the DLLs of a mod
/// folder share one, a DLL on its own has one --, which shares the host's assemblies and resolves the mod's own
/// dependencies beside it. A DLL with no modules (a mod's dependency) loads and contributes nothing, and a native
/// library is left for the mod's own code to load.
/// </remarks>
/// <cleanupVersion>2</cleanupVersion>
public static class ModuleLoader
{
    /// <summary>A factory for every public concrete IModule&lt;TContext&gt; in the DLLs in modsDirectory, in file-name order.</summary>
    /// <remarks>Each type is constructed once here, so a type that won't construct is reported now rather than failing a build later.</remarks>
    /// <param name="modsDirectory">The directory containing the module DLLs.</param>
    public static ModuleLoadResult<TContext> LoadFromDirectory<TContext>(string modsDirectory)
    {
        return LoadFromDirectory<TContext>(modsDirectory, isOneMod: false);
    }

    /// <param name="isOneMod">Whether the DLLs are one mod's, loaded into one context so they share their types; otherwise each has a context of its own.</param>
    /// <param name="onlyFiles">The names of the DLLs to load; every one when null.</param>
    private static ModuleLoadResult<TContext> LoadFromDirectory<TContext>(string directory, bool isOneMod, IReadOnlySet<string>? onlyFiles = null)
    {
        var moduleFactories = new List<ModuleFactory<TContext>>();
        var failures = new List<ModuleFailure>();

        if (!Directory.Exists(directory))
        {
            return new ModuleLoadResult<TContext>(moduleFactories, failures);
        }

        string[] dllPaths;
        try
        {
            dllPaths = [.. Directory.GetFiles(directory, "*.dll", SearchOption.TopDirectoryOnly).Where(path => onlyFiles?.Contains(Path.GetFileName(path)) != false && !IsNativeLibrary(path))];
        }
        catch (Exception exception) when (FileReplacement.IsFileProblem(exception))
        {
            failures.Add(new ModuleFailure(directory, exception));
            return new ModuleLoadResult<TContext>(moduleFactories, failures);
        }

        Array.Sort(dllPaths, StringComparer.Ordinal);

        var sharedContext = isOneMod && dllPaths.Length > 0 ? new ModAssemblyLoadContext(Path.GetFileName(directory), dllPaths) : null;
        foreach (var dllPath in dllPaths)
        {
            LoadModulesFromAssembly(dllPath, sharedContext, moduleFactories, failures);
        }

        return new ModuleLoadResult<TContext>(moduleFactories, failures);
    }

    /// <summary>Whether path is a whole DLL with no .NET metadata: a library a mod calls, which holds no modules. A file that isn't a DLL at all isn't one, so it is reported as it fails to load.</summary>
    private static bool IsNativeLibrary(string path)
    {
        try
        {
            using var reader = new PEReader(File.OpenRead(path));
            return !reader.HasMetadata;
        }
        catch (Exception exception) when (exception is BadImageFormatException || FileReplacement.IsFileProblem(exception))
        {
            return false;
        }
    }

    /// <summary>The folder inside a mod's folder that holds its content tables, a Mod content layer.</summary>
    public const string DefinitionsDirectoryName = "Definitions";

    /// <summary>What a mod's content layer is named before the mod's own name ("Mod ExampleMod").</summary>
    public const string ContentLayerNamePrefix = "Mod ";

    /// <summary>The name of every mod in modsDirectory, which need not exist: a mod's folder, or the file of a DLL directly in it. None is loaded.</summary>
    /// <exception cref="IOException">modsDirectory can't be read; UnauthorizedAccessException likewise.</exception>
    public static IReadOnlyList<string> InstalledMods(string modsDirectory)
    {
        if (!Directory.Exists(modsDirectory))
        {
            return [];
        }

        var looseDlls = Directory.GetFiles(modsDirectory, "*.dll", SearchOption.TopDirectoryOnly).Where(static path => !IsNativeLibrary(path));
        var folders = Directory.GetDirectories(modsDirectory)
            .Where(static folder => Directory.Exists(Path.Combine(folder, DefinitionsDirectoryName)) || Directory.EnumerateFiles(folder, "*.dll", SearchOption.TopDirectoryOnly).Any());
        return [.. looseDlls.Concat(folders).Select(static path => Path.GetFileName(path)).Order(StringComparer.Ordinal)];
    }

    /// <summary>Every mod in modsDirectory, in name order: each subfolder is one mod -- the modules of every DLL directly in it, and its Definitions folder as a content layer named "Mod " and the folder's name -- and each module in a DLL directly in modsDirectory is a mod of its own with no content.</summary>
    /// <remarks>
    /// A mod's modules and content are kept and dropped together, so content that needs its own mod's codecs is never
    /// read without them: a folder in which any DLL or module fails to load or construct is left out whole, its failures
    /// reported as LoadFromDirectory reports them and one more naming the mod. A folder with neither a DLL nor a
    /// Definitions folder isn't a mod. A mod's settings.json that can't be read costs it its settings only.
    /// A DLL left out of onlyMods is still loaded, its modules unused, when a DLL beside it that is loaded depends on it.
    /// </remarks>
    /// <param name="onlyMods">Which mods to load, named as InstalledMods does; every one when null. Nothing of the others is loaded or read.</param>
    public static ModLoadResult<TContext> LoadMods<TContext>(string modsDirectory, IReadOnlySet<string>? onlyMods = null)
    {
        var packages = new List<ModPackage<TContext>>();
        var failures = new List<ModuleFailure>();
        if (!Directory.Exists(modsDirectory))
        {
            return new ModLoadResult<TContext>(packages, failures);
        }

        var looseModules = LoadFromDirectory<TContext>(modsDirectory, isOneMod: false, onlyMods);
        failures.AddRange(looseModules.Failures);
        packages.AddRange(looseModules.ModuleFactories.Select(factory => new ModPackage<TContext>(factory.ModuleType.Name, factory.ModuleType.FullName ?? factory.ModuleType.Name, [factory], Content: null, Settings: null)));

        string[] folders;
        try
        {
            folders = [.. Directory.GetDirectories(modsDirectory).Where(folder => onlyMods?.Contains(Path.GetFileName(folder)) != false)];
        }
        catch (Exception exception) when (FileReplacement.IsFileProblem(exception))
        {
            failures.Add(new ModuleFailure(modsDirectory, exception));
            return new ModLoadResult<TContext>(packages, failures);
        }

        Array.Sort(folders, StringComparer.Ordinal);
        foreach (var folder in folders)
        {
            var name = Path.GetFileName(folder);
            var modules = LoadFromDirectory<TContext>(folder, isOneMod: true);
            failures.AddRange(modules.Failures);
            if (modules.Failures.Count > 0)
            {
                failures.Add(new ModuleFailure(folder, new InvalidOperationException($"Mod {name} is left out, its modules and content together: {modules.Failures.Count} of its DLLs or modules failed to load.")));
                continue;
            }

            var definitions = Path.Combine(folder, DefinitionsDirectoryName);
            var content = Directory.Exists(definitions) ? Content.ContentLayer.FromDirectory(ContentLayerNamePrefix + name, Content.ContentLayerKind.Mod, definitions) : null;
            if (modules.ModuleFactories.Count > 0 || content is not null)
            {
                var settingsPath = Path.Combine(folder, Settings.FileSettingsSource.FileName);
                var settings = File.Exists(settingsPath) ? Settings.FileSettingsSource.Read(settingsPath, Settings.SettingsLayer.Mod) : null;
                packages.Add(new ModPackage<TContext>(name, folder, modules.ModuleFactories, content, settings));
            }
        }

        return new ModLoadResult<TContext>(packages, failures);
    }

    private static void LoadModulesFromAssembly<TContext>(string dllPath, ModAssemblyLoadContext? sharedContext, List<ModuleFactory<TContext>> moduleFactories, List<ModuleFailure> failures)
    {
        Assembly assembly;
        try
        {
            assembly = (sharedContext ?? new ModAssemblyLoadContext(Path.GetFileNameWithoutExtension(dllPath), [dllPath])).LoadModDll(dllPath);
        }
        catch (Exception exception)
        {
            failures.Add(new ModuleFailure(dllPath, exception));
            return;
        }

        Type[] types;
        try
        {
            types = assembly.GetTypes();
        }
        catch (ReflectionTypeLoadException exception)
        {
            types = [.. exception.Types.Where(type => type is not null).Cast<Type>()];
            failures.Add(new ModuleFailure(dllPath, exception));
        }

        foreach (var type in types)
        {
            if (!IsPublicConcreteModuleType(type))
            {
                continue;
            }

            if (!typeof(IModule<TContext>).IsAssignableFrom(type))
            {
                failures.Add(new ModuleFailure($"{dllPath}:{type.FullName}", new InvalidOperationException($"{type.Name} is a module, but not an {nameof(IModule)}<{typeof(TContext).Name}>.")));
                continue;
            }

            try
            {
                Activator.CreateInstance(type);
                moduleFactories.Add(new ModuleFactory<TContext>(type, () => (IModule<TContext>)Activator.CreateInstance(type)!));
            }
            catch (Exception exception)
            {
                failures.Add(new ModuleFailure($"{dllPath}:{type.FullName}", exception));
            }
        }
    }

    private static bool IsPublicConcreteModuleType(Type type) =>
        typeof(IModule).IsAssignableFrom(type) && type is { IsClass: true, IsAbstract: false, IsPublic: true };

    /// <summary>One mod's load context: the host's assemblies come from the default context, anything else from its DLLs' deps.json files or its folder.</summary>
    /// <remarks>
    /// Collectible: not hot-reload mid-session (the factories and module instances keep the assembly rooted for as long as
    /// anything holds them), but the option to unload between sessions, and isolation of one mod's types from another's.
    /// An assembly the host already has always resolves to the host's copy, so a mod that ships its own Engine.dll still
    /// shares the host's types.
    /// </remarks>
    private sealed class ModAssemblyLoadContext(string name, IReadOnlyList<string> modDllPaths) : AssemblyLoadContext(name, isCollectible: true)
    {
        private readonly Dictionary<string, AssemblyDependencyResolver> _dependencyResolversByDllPath = [];
        private readonly string _modDirectory = Path.GetDirectoryName(modDllPaths[0])!;

        /// <summary>Loads one of the mod's DLLs, or returns it when another of them already brought it in.</summary>
        public Assembly LoadModDll(string dllPath)
        {
            _dependencyResolversByDllPath.TryAdd(dllPath, new AssemblyDependencyResolver(dllPath));
            var assemblyName = AssemblyName.GetAssemblyName(dllPath);
            return Assemblies.FirstOrDefault(assembly => assembly.GetName().Name == assemblyName.Name) ?? LoadFromAssemblyPath(dllPath);
        }

        protected override Assembly? Load(AssemblyName assemblyName)
        {
            if (IsHostAssembly(assemblyName))
            {
                return null;
            }

            foreach (var dependencyResolver in _dependencyResolversByDllPath.Values)
            {
                if (dependencyResolver.ResolveAssemblyToPath(assemblyName) is { } resolvedPath)
                {
                    return LoadFromAssemblyPath(resolvedPath);
                }
            }

            var besideModPath = Path.Combine(_modDirectory, $"{assemblyName.Name}.dll");
            return File.Exists(besideModPath) ? LoadFromAssemblyPath(besideModPath) : null;
        }

        protected override IntPtr LoadUnmanagedDll(string unmanagedDllName)
        {
            foreach (var dependencyResolver in _dependencyResolversByDllPath.Values)
            {
                if (dependencyResolver.ResolveUnmanagedDllToPath(unmanagedDllName) is { } resolvedPath)
                {
                    return LoadUnmanagedDllFromPath(resolvedPath);
                }
            }

            return IntPtr.Zero;
        }

        private static bool IsHostAssembly(AssemblyName assemblyName)
        {
            foreach (var hostAssembly in Default.Assemblies)
            {
                if (AssemblyName.ReferenceMatchesDefinition(assemblyName, hostAssembly.GetName()))
                {
                    return true;
                }
            }

            return File.Exists(Path.Combine(AppContext.BaseDirectory, $"{assemblyName.Name}.dll"));
        }
    }
}
