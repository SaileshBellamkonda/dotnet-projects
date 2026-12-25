#nullable enable

namespace GoldBull.Berth.Runtimes.Cli;

/// <summary>
/// Names the kind of resource a command addresses, which gives a message such as "object not found" its meaning.
/// </summary>
internal enum CliResource
{
	/// <summary>
	/// A container.
	/// </summary>
	Container,

	/// <summary>
	/// An image.
	/// </summary>
	Image,

	/// <summary>
	/// A network.
	/// </summary>
	Network,

	/// <summary>
	/// A volume.
	/// </summary>
	Volume,
}
