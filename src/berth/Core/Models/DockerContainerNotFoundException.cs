#nullable enable

using System.Diagnostics.CodeAnalysis;
using System.Net;

using JetBrains.Annotations;

namespace GoldBull.Berth.Models;

/// <summary>
/// Represents the failure to find a container.
/// </summary>
[SuppressMessage("Design", "CA1032:Implement standard exception constructors", Justification = "A failure without its status code would be classified wrongly.")]
[SuppressMessage("Roslynator", "RCS1194:Implement exception constructors", Justification = "A failure without its status code would be classified wrongly.")]
[PublicAPI]
public sealed class DockerContainerNotFoundException : DockerApiException
{
	/// <summary>
	/// Initializes a new instance of the <see cref="DockerContainerNotFoundException" /> class.
	/// </summary>
	/// <param name="statusCode">The status code that matches the failure.</param>
	/// <param name="responseBody">The text the runtime returned.</param>
	public DockerContainerNotFoundException(HttpStatusCode statusCode, string? responseBody)
		: base(statusCode, responseBody)
	{
	}
}
