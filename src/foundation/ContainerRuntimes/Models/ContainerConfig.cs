namespace GoldBull.ContainerRuntimes.Models;

/// <summary>
/// Describes what an inspected container was created with.
/// </summary>
[SuppressMessage("Usage", "CA2227:Collection properties should be read only", Justification = "The runtime driver assigns the collections, as with the types these replace.")]
[PublicAPI]
public sealed class ContainerConfig
{
	/// <summary>
	/// Gets or sets the environment variables, each as <c>NAME=value</c>, those of the image included.
	/// </summary>
	/// <value>The variables, which may hold secrets. The default is <see langword="null" />.</value>
	public IList<string>? Env { get; set; }

	/// <summary>
	/// Gets or sets the labels.
	/// </summary>
	/// <value>The labels. The default is <see langword="null" />.</value>
	public IDictionary<string, string>? Labels { get; set; }
}
