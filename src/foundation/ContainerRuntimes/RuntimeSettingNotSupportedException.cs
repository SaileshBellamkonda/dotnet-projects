namespace GoldBull.ContainerRuntimes;

/// <summary>
/// Represents the failure to apply a setting on a runtime. Nothing is ever dropped silently.
/// </summary>
/// <remarks>
/// Initializes a new instance of the <see cref="RuntimeSettingNotSupportedException" /> class.
/// </remarks>
/// <param name="runtimeName">The name of the runtime.</param>
/// <param name="setting">The setting.</param>
[SuppressMessage("Design", "CA1032:Implement standard exception constructors", Justification = "Without the runtime and the setting the failure says nothing.")]
[SuppressMessage("Roslynator", "RCS1194:Implement exception constructors", Justification = "Without the runtime and the setting the failure says nothing.")]
public sealed class RuntimeSettingNotSupportedException(string runtimeName, SettingRejection setting) : NotSupportedException($"The '{runtimeName}' runtime cannot apply the setting '{setting.Name}'." + (setting.SupportedByAnotherRuntime ? " Another runtime can." : string.Empty))
{
	/// <summary>
	/// Gets the name of the runtime.
	/// </summary>
	/// <value>The runtime name.</value>
	public string RuntimeName { get; } = runtimeName;

	/// <summary>
	/// Gets the setting.
	/// </summary>
	/// <value>The setting.</value>
	public SettingRejection Setting { get; } = setting;

	/// <summary>Gets the identifier of a container that was refused and could not be removed, so that it is still on the engine.</summary>
	/// <value><see langword="null"/> when nothing was left.</value>
	public string? LeftContainerId { get; init; }

	/// <inheritdoc />
	public override string Message => LeftContainerId is null ? base.Message : $"{base.Message} The container '{LeftContainerId}' could not be removed.";
}
