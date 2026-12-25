#nullable enable

using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;

using JetBrains.Annotations;

namespace GoldBull.Berth.Models;

/// <summary>
/// Describes the container to create.
/// </summary>
[SuppressMessage("Usage", "CA2227:Collection properties should be read only", Justification = "Parameter modifiers and the runtime driver assign the collections, as with the types these replace.")]
[PublicAPI]
public sealed class CreateContainerParameters
{
	/// <summary>
	/// Gets or sets the image reference.
	/// </summary>
	/// <value>The image reference. The default is <see langword="null" />.</value>
	public string? Image { get; set; }

	/// <summary>
	/// Gets or sets the platform, for example <c>linux/amd64</c>.
	/// </summary>
	/// <value>The platform, for example <c>linux/amd64</c>. The default is <see langword="null" />.</value>
	public string? Platform { get; set; }

	/// <summary>
	/// Gets or sets the container name.
	/// </summary>
	/// <value>The container name. The default is <see langword="null" />.</value>
	public string? Name { get; set; }

	/// <summary>
	/// Gets or sets the host name inside the container.
	/// </summary>
	/// <value>The host name inside the container. The default is <see langword="null" />.</value>
	public string? Hostname { get; set; }

	/// <summary>
	/// Gets or sets the user that runs the container process.
	/// </summary>
	/// <value>The user that runs the container process. The default is <see langword="null" />.</value>
	public string? User { get; set; }

	/// <summary>
	/// Gets or sets the working directory of the container process.
	/// </summary>
	/// <value>The working directory of the container process. The default is <see langword="null" />.</value>
	public string? WorkingDir { get; set; }

	/// <summary>
	/// Gets or sets the entrypoint that replaces the one of the image.
	/// </summary>
	/// <value>The entrypoint that replaces the one of the image. The default is <see langword="null" />.</value>
	public IList<string>? Entrypoint { get; set; }

	/// <summary>
	/// Gets or sets the command that replaces the one of the image.
	/// </summary>
	/// <value>The command that replaces the one of the image. The default is <see langword="null" />.</value>
	public IList<string>? Cmd { get; set; }

	/// <summary>
	/// Gets or sets the environment variables, each as <c>NAME=value</c>.
	/// </summary>
	/// <value>The environment variables, each as <c>NAME=value</c>. The default is <see langword="null" />.</value>
	public IList<string>? Env { get; set; }

	/// <summary>
	/// Gets or sets the container labels.
	/// </summary>
	/// <value>The container labels. The default is an empty dictionary.</value>
	public IDictionary<string, string> Labels { get; set; } = new Dictionary<string, string>(StringComparer.Ordinal);

	/// <summary>
	/// Gets or sets the exposed ports, keyed like <c>80/tcp</c>.
	/// </summary>
	/// <value>The exposed ports, keyed like <c>80/tcp</c>. The default is <see langword="null" />.</value>
	public IDictionary<string, EmptyStruct>? ExposedPorts { get; set; }

	/// <summary>
	/// Gets or sets the health check that replaces the one of the image.
	/// </summary>
	/// <value>The health check that replaces the one of the image. The default is <see langword="null" />.</value>
	public HealthcheckConfig? Healthcheck { get; set; }

	/// <summary>
	/// Gets or sets the settings that depend on the host.
	/// </summary>
	/// <value>The settings that depend on the host. The default is an empty instance.</value>
	public HostConfig HostConfig { get; set; } = new();

	/// <summary>
	/// Gets or sets the networks to connect the container to.
	/// </summary>
	/// <value>The networks to connect the container to. The default is an empty instance.</value>
	public NetworkingConfig NetworkingConfig { get; set; } = new();
}
