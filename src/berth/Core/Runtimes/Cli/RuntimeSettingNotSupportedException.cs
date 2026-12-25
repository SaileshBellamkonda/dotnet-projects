#nullable enable

using System;
using System.Diagnostics.CodeAnalysis;

namespace GoldBull.Berth.Runtimes.Cli;

/// <summary>
/// Represents the failure to apply a setting on a runtime. Nothing is ever dropped silently.
/// </summary>
[SuppressMessage("Design", "CA1032:Implement standard exception constructors", Justification = "Without the runtime and the setting the failure says nothing.")]
[SuppressMessage("Roslynator", "RCS1194:Implement exception constructors", Justification = "Without the runtime and the setting the failure says nothing.")]
internal sealed class RuntimeSettingNotSupportedException : NotSupportedException
{
	/// <summary>
	/// Initializes a new instance of the <see cref="RuntimeSettingNotSupportedException" /> class.
	/// </summary>
	/// <param name="runtimeName">The name of the runtime.</param>
	/// <param name="setting">The setting.</param>
	public RuntimeSettingNotSupportedException(string runtimeName, SettingRejection setting)
		: base($"The '{runtimeName}' runtime cannot apply the setting '{setting.Name}'." + (setting.SupportedByAnotherRuntime ? " Another runtime can." : string.Empty))
	{
		RuntimeName = runtimeName;
		Setting = setting;
	}

	/// <summary>
	/// Gets the name of the runtime.
	/// </summary>
	/// <value>The runtime name.</value>
	public string RuntimeName { get; }

	/// <summary>
	/// Gets the setting.
	/// </summary>
	/// <value>The setting.</value>
	public SettingRejection Setting { get; }
}
