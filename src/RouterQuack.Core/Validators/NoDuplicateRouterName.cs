using RouterQuack.Core.Extensions;

namespace RouterQuack.Core.Validators;

/// <summary>
/// Generate an error if there are duplicate router names within the same AS. Routers in different ASes may share a name.
/// </summary>
public class NoDuplicateRouterName(ILogger<NoDuplicateRouterName> logger, Context context) : IValidator
{
    public string BeginMessage => "Ensuring no routers with a common name exist";
    public ILogger Logger { get; } = logger;
    public Context Context { get; } = context;
    

    public void Validate()
    {
        foreach (var autonomousSystem in Context.Asses)
        {
            var routers = autonomousSystem.Routers
                .CountBy(n => n.Name)
                .Where(c => c.Value > 1)
                .Select(i => i.Key);

            foreach (var router in routers)
                this.LogError(
                    "Duplicate routers with same name \"{RouterName}\" in AS {AsNumber}.",
                    router,
                    autonomousSystem.Number);
        }
    }
}
