using System.Diagnostics;
using ContextDepot.Application.ActivityRecords;

namespace ContextDepot.Telemetry;

/// <summary>Allocates the single native identity shared by a local product record and its eventual wire projection.</summary>
internal sealed class ProductSpanSource : IDisposable
{
    private readonly ActivitySource source = new(ActivityTelemetry.ScopeName, ActivityTelemetry.ScopeVersion);
    private readonly ActivityListener listener;

    public ProductSpanSource()
    {
        listener = new ActivityListener
        {
            ShouldListenTo = candidate => candidate == source,
            Sample = (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.PropagationData
        };
        ActivitySource.AddActivityListener(listener);
    }

    public Activity? CreateDetached(ActivityContext parent, DateTimeOffset start)
    {
        // Do not infer another ambient parent or leave this Activity current in the tool/DB code.
        var previous = Activity.Current;
        try
        {
            Activity.Current = null;
            var cleanParent = new ActivityContext(parent.TraceId, parent.SpanId, ActivityTraceFlags.None);
            var activity = source.StartActivity(ActivityTelemetry.CallName, ActivityKind.Internal, cleanParent, startTime: start);
            activity?.Stop();
            return activity;
        }
        catch (Exception)
        {
            // A listener cannot make local product capture depend on export instrumentation.
            return null;
        }
        finally { Activity.Current = previous; }
    }

    public void Dispose()
    {
        listener.Dispose();
        source.Dispose();
    }
}
