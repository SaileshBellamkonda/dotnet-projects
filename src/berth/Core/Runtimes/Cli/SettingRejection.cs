#nullable enable

namespace GoldBull.Berth.Runtimes.Cli;

/// <summary>
/// Describes a setting that a runtime cannot apply.
/// </summary>
/// <param name="Name">The setting, as the property path of the create request, for example <c>HostConfig.Privileged</c>.</param>
/// <param name="SupportedByAnotherRuntime">
/// <see langword="true" /> if a runtime of the same host platform can apply it, so the container can be placed there.
/// </param>
internal readonly record struct SettingRejection(string Name, bool SupportedByAnotherRuntime);
