using AgShell.Core;
using AgShell.Protocol;

namespace AgShell.App
{
    internal interface IProjectionEntry
    {
        Guid Id { get; }
    }

    internal readonly record struct ProjectionFlags(bool Zoomed, bool Minimized, bool Fullscreen);

    internal interface IProjectionOwner<TEntry> where TEntry : class, IProjectionEntry
    {
        TEntry ProjectionEntry { get; }
        bool ProjectionAccess { get; }
        IntPtr ProjectionHandle { get; }
        AppModel ProjectionModel { get; }
        ProjectionFlags ReadProjectionFlags();
    }

    internal static class WindowProjection
    {
        internal static ControlResponse Read<TEntry, TOwner>(ControlRequest request, IReadOnlyList<TEntry> entries, IReadOnlyList<TOwner> owners)
            where TEntry : class, IProjectionEntry
            where TOwner : class, IProjectionOwner<TEntry>
        {
            if (request.Target is not string target || (target.Length != 36 || !Guid.TryParseExact(target, "D", out Guid id)))
                return ControlResponse.Failure("window.projection requires a full window ID");
            if (request.Args is ControlArgs args)
            {
                if (args.Window is string scope && (scope.Length != 36 || !Guid.TryParseExact(scope, "D", out Guid scopeId) || scopeId != id))
                    return ControlResponse.Failure("window.projection has a conflicting window scope");
                if (args with { Window = null } != new ControlArgs())
                    return ControlResponse.Failure("window.projection does not support other arguments");
            }

            try
            {
                TEntry? entry = null;
                foreach (TEntry candidate in entries)
                {
                    if (candidate.Id != id) continue;
                    if (entry is not null) return ControlResponse.Failure("window.projection has an ambiguous window ID");
                    entry = candidate;
                }
                if (entry is null) return ControlResponse.Failure("no such window: " + target);
                TOwner? owner = null;
                foreach (TOwner candidate in owners)
                {
                    if (!ReferenceEquals(candidate.ProjectionEntry, entry)) continue;
                    if (owner is not null) return ControlResponse.Failure("window.projection has an ambiguous owner");
                    owner = candidate;
                }
                if (owner is null) return ControlResponse.Failure("window not open");
                if (!owner.ProjectionAccess) return ControlResponse.Failure("window.projection requires the owner dispatcher");
                IntPtr handle = owner.ProjectionHandle;
                if (handle == IntPtr.Zero) return ControlResponse.Failure("window.projection owner HWND is unavailable");
                AppModel model = owner.ProjectionModel;
                int workspaceCount = model.Workspaces.Count;
                int sessionCount = 0;
                foreach (Workspace workspace in model.Workspaces)
                    sessionCount = checked(sessionCount + workspace.Sessions.Count);
                ProjectionFlags flags = owner.ReadProjectionFlags();
                return ControlResponse.Success(new ControlResult
                {
                    WindowProjection = new ControlWindowProjection
                    {
                        SchemaVersion = 1,
                        WindowId = owner.ProjectionEntry.Id.Wire(),
                        Open = true,
                        OwnerHwnd = "0x" + unchecked((nuint)handle).ToString("X"),
                        RegistryRowCount = entries.Count,
                        WorkspaceCount = workspaceCount,
                        SessionCount = sessionCount,
                        Zoomed = flags.Zoomed,
                        Minimized = flags.Minimized,
                        Fullscreen = flags.Fullscreen,
                    },
                });
            }
            catch (OverflowException)
            {
                return ControlResponse.Failure("window.projection count overflow");
            }
            catch (Exception)
            {
                return ControlResponse.Failure("window.projection sample failed");
            }
        }
    }
}
