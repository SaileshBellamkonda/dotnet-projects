namespace GoldBull.ContainerRuntimes.Models;

/// <summary>
/// Describes how the engine keeps the logs of a container.
/// </summary>
[SuppressMessage("Usage", "CA2227:Collection properties should be read only", Justification = "The runtime driver assigns the collections, as with the types these replace.")]
[PublicAPI]
public sealed class LogConfig
{
	/// <summary>
	/// Gets or sets the log driver, for example <c>json-file</c>.
	/// </summary>
	/// <value>The driver. The default is <see langword="null" />, which takes the one of the engine.</value>
	public string? Type { get; set; }

	/// <summary>
	/// Gets or sets the options of the log driver.
	/// </summary>
	/// <value>The options by name. The default is <see langword="null" />.</value>
	public IDictionary<string, string>? Config { get; set; }
}
