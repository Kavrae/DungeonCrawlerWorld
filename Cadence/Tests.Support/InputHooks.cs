using System.Reflection;
using UIEngine.Input;

namespace TestSupport;

/// <summary>Finds input handlers whose methods have drifted from the hooks they are meant to implement.</summary>
/// <remarks>
/// The input hooks' members have default bodies, so a handler method whose signature drifts from the hook's (a parameter
/// added or removed) still compiles, as an unrelated method the controller never calls.
/// </remarks>
public static class InputHooks
{
    private static readonly Type[] HookInterfaces = [typeof(IUiInputHandler), typeof(IContentDropHandler)];

    /// <summary>Every public method a handler in assembly declares under a hook member's name that isn't that member's implementation.</summary>
    public static IReadOnlyList<string> DriftedMethodsIn(Assembly assembly)
    {
        var drifted = new List<string>();
        foreach (var type in assembly.GetTypes().Where(static type => type is { IsClass: true, IsAbstract: false }))
        {
            foreach (var hook in HookInterfaces.Where(hook => hook.IsAssignableFrom(type)))
            {
                var implementations = type.GetInterfaceMap(hook).TargetMethods.ToHashSet();
                var hookMemberNames = hook.GetMethods().Select(static method => method.Name).ToHashSet();

                drifted.AddRange(type.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)
                    .Where(method => hookMemberNames.Contains(method.Name) && !implementations.Contains(method))
                    .Select(method => $"{type.Name}.{method.Name}"));
            }
        }

        return drifted;
    }
}
