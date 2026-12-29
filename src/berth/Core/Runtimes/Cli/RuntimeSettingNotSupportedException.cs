namespace GoldBull.Berth.Runtimes.Cli;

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
internal sealed class RuntimeSettingNotSupportedException(string runtimeName, SettingRejection setting) : NotSupportedException($"The '{runtimeName}' runtime cannot apply the setting '{setting.Name}'." + (setting.SupportedByAnotherRuntime ? " Another runtime can." : string.Empty))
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
}
