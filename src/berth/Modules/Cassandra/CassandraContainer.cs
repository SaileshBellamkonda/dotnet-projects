// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

#nullable enable

namespace GoldBull.Berth.Modules.Cassandra;

/// <inheritdoc cref="DockerContainer" />
[PublicAPI]
public sealed class CassandraContainer : DockerContainer, IDatabaseContainer
{
	/// <summary>
	/// Initializes a new instance of the <see cref="CassandraContainer" /> class.
	/// </summary>
	/// <param name="configuration">The container configuration.</param>
	public CassandraContainer(CassandraConfiguration configuration)
		: base(configuration)
	{
	}

	/// <summary>
	/// Gets the Cassandra connection string.
	/// </summary>
	/// <returns>The Cassandra connection string.</returns>
	public string GetConnectionString()
	{
		string publicPort = GetMappedPublicPort(CassandraBuilder.CqlPort).ToString(CultureInfo.InvariantCulture);

		Dictionary<string, string> properties = new();
		properties.Add("Contact Points", Hostname);
		properties.Add("Port", publicPort);
		properties.Add("Cluster Name", $"{Hostname}:{publicPort}");
		return string.Join(";", properties.Select(property => string.Join("=", property.Key, property.Value)));
	}

	/// <summary>
	/// Executes the CQL script in the Cassandra container.
	/// </summary>
	/// <remarks>
	/// The script content is encoded using <see cref="Encoding.Default" />.
	/// </remarks>
	/// <param name="scriptContent">The content of the CQL script to execute.</param>
	/// <param name="ct">Cancellation token.</param>
	/// <returns>Task that completes when the CQL script has been executed.</returns>
	public Task<ExecResult> ExecScriptAsync(string scriptContent, CancellationToken ct = default)
	{
		return ExecScriptAsync(scriptContent, Encoding.Default, ct);
	}

	/// <summary>
	/// Executes the CQL script in the Cassandra container.
	/// </summary>
	/// <param name="scriptContent">The content of the CQL script to execute.</param>
	/// <param name="encoding">The encoding used to write the script content to the container.</param>
	/// <param name="ct">Cancellation token.</param>
	/// <returns>Task that completes when the CQL script has been executed.</returns>
	public async Task<ExecResult> ExecScriptAsync(string scriptContent, Encoding encoding, CancellationToken ct = default)
	{
		ArgumentNullException.ThrowIfNull(encoding);

		string scriptFilePath = string.Join("/", string.Empty, "tmp", Guid.NewGuid().ToString("D"), Path.GetRandomFileName());

		await CopyAsync(encoding.GetBytes(scriptContent), scriptFilePath, fileMode: Unix.FileMode644, ct: ct)
			.ConfigureAwait(false);

		return await ExecAsync(["cqlsh", "--file", scriptFilePath], ct)
			.ConfigureAwait(false);
	}
}
