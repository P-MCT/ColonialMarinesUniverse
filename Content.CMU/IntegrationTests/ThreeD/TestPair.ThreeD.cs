#nullable enable
using Content.Client.CMU14.ThreeD;
using Content.IntegrationTests.CMU14.ThreeD;

namespace Content.IntegrationTests.Pair;

public sealed partial class TestPair
{
    private CMU3DModelLibrary.Lease? _threeDLibrary;

    // Most 3D cases exercise a model or a saved map. Reuse the same client-side
    // library across round resets instead of reading the full catalog for each
    // case. Access and lifecycle tests must start without an existing owner.
    internal Task PrepareThreeDLibrary(string? test)
    {
        const string prefix = "Content.IntegrationTests.CMU14.ThreeD.";
        var reuse = test != null &&
                    test.StartsWith(prefix, StringComparison.Ordinal) &&
                    !test.StartsWith(prefix + nameof(CMU3DAccessTest) + ".", StringComparison.Ordinal) &&
                    !test.StartsWith(prefix + nameof(CMU3DModelLoadingTest) + ".", StringComparison.Ordinal);
        if (!reuse && _threeDLibrary == null)
            return Task.CompletedTask;

        return Client.WaitPost(() =>
        {
            if (reuse)
            {
                _threeDLibrary ??= Client.ResolveDependency<CMU3DModelLibrary>().AcquireWorld();
                _threeDLibrary.EnsureLoaded();
                return;
            }

            _threeDLibrary?.Dispose();
            _threeDLibrary = null;
        });
    }
}
