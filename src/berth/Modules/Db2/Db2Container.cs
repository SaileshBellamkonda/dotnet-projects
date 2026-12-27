// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

#nullable enable

namespace GoldBull.Berth.Modules.Db2;

/// <inheritdoc cref="DockerContainer" />
[PublicAPI]
public sealed class Db2Container : DockerContainer, IDatabaseContainer
{
	private readonly Db2Configuration _configuration;

	/// <summary>
	/// Initializes a new instance of the <see cref="Db2Container" /> class.
	/// </summary>
	/// <param name="configuration">The container configuration.</param>
	public Db2Container(Db2Configuration configuration)
		: base(configuration)
	{
		_configuration = configuration;
	}

	/// <summary>
	/// Gets the Db2 connection string.
	/// </summary>
	/// <returns>The Db2 connection string.</returns>
	public string GetConnectionString()
	{
		Dictionary<string, string> properties = new();
		properties.Add("Server", Hostname + ":" + GetMappedPublicPort(Db2Builder.Db2Port));
		properties.Add("Database", _configuration.Database);
		properties.Add("UID", _configuration.Username);
		properties.Add("PWD", _configuration.Password);
		return string.Join(";", properties.Select(property => string.Join("=", property.Key, property.Value)));
	}

	/// <summary>
	/// Executes the SQL script in the Db2 container.
	/// </summary>
	/// <remarks>
	/// The script content is encoded using <see cref="Encoding.Default" />.
	/// </remarks>
	/// <param name="scriptContent">The content of the SQL script to execute.</param>
	/// <param name="ct">Cancellation token.</param>
	/// <returns>Task that completes when the SQL script has been executed.</returns>
	public Task<ExecResult> ExecScriptAsync(string scriptContent, CancellationToken ct = default)
	{
		return ExecScriptAsync(scriptContent, Encoding.Default, ct);
	}

	/// <summary>
	/// Executes the SQL script in the Db2 container.
	/// </summary>
	/// <param name="scriptContent">The content of the SQL script to execute.</param>
	/// <param name="encoding">The encoding used to write the script content to the container.</param>
	/// <param name="ct">Cancellation token.</param>
	/// <returns>Task that completes when the SQL script has been executed.</returns>
	public async Task<ExecResult> ExecScriptAsync(string scriptContent, Encoding encoding, CancellationToken ct = default)
	{
		ArgumentNullException.ThrowIfNull(encoding);

		const string db2ShellCommandFormat = "su - {1} -c \"db2 connect to {0} && db2 -tvf '{2}'\"";

		string scriptFilePath = string.Join("/", string.Empty, "tmp", Guid.NewGuid().ToString("D"), Path.GetRandomFileName());

		string db2ShellCommand = string.Format(CultureInfo.InvariantCulture, db2ShellCommandFormat, _configuration.Database, _configuration.Username, scriptFilePath);

		await CopyAsync(encoding.GetBytes(scriptContent), scriptFilePath, fileMode: Unix.FileMode644, ct: ct)
			.ConfigureAwait(false);

		return await ExecAsync(["/bin/sh", "-c", db2ShellCommand], ct)
			.ConfigureAwait(false);
	}
}
