// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

namespace GoldBull.Berth.Modules.FirebirdSql;

/// <inheritdoc cref="DockerContainer" />
/// <summary>
/// Initializes a new instance of the <see cref="FirebirdSqlContainer" /> class.
/// </summary>
/// <param name="configuration">The container configuration.</param>
[PublicAPI]
public sealed class FirebirdSqlContainer(FirebirdSqlConfiguration configuration) : DockerContainer(configuration), IDatabaseContainer
{
	private readonly FirebirdSqlConfiguration _configuration = configuration;

	/// <summary>
	/// Gets the FirebirdSql connection string.
	/// </summary>
	/// <returns>The FirebirdSql connection string.</returns>
	public string GetConnectionString()
	{
		var properties = new Dictionary<string, string>
		{
			{ "DataSource", Hostname },
			{ "Port", GetMappedPublicPort(FirebirdSqlBuilder.FIREBIRD_SQL_PORT).ToString(CultureInfo.InvariantCulture) },
			{ "Database", _configuration.Database },
			{ "User", _configuration.Username },
			{ "Password", _configuration.Password }
		};
		return string.Join(";", properties.Select(property => string.Join("=", property.Key, property.Value)));
	}

	/// <summary>
	/// Executes the SQL script in the FirebirdSql container.
	/// </summary>
	/// <remarks>
	/// The script content is encoded using <see cref="Encoding.Default" />.
	/// </remarks>
	/// <param name="scriptContent">The content of the SQL script to execute.</param>
	/// <param name="ct">Cancellation token.</param>
	/// <returns>Task that completes when the SQL script has been executed.</returns>
	public Task<ExecResult> ExecScriptAsync(string scriptContent, CancellationToken ct = default) => ExecScriptAsync(scriptContent, Encoding.Default, ct);

	/// <summary>
	/// Executes the SQL script in the FirebirdSql container.
	/// </summary>
	/// <param name="scriptContent">The content of the SQL script to execute.</param>
	/// <param name="encoding">The encoding used to write the script content to the container.</param>
	/// <param name="ct">Cancellation token.</param>
	/// <returns>Task that completes when the SQL script has been executed.</returns>
	public async Task<ExecResult> ExecScriptAsync(string scriptContent, Encoding encoding, CancellationToken ct = default)
	{
		ArgumentNullException.ThrowIfNull(encoding);

		string scriptFilePath = string.Join("/", string.Empty, "tmp", Guid.NewGuid().ToString("D"), Path.GetRandomFileName());

		await CopyAsync(encoding.GetBytes(scriptContent), scriptFilePath, fileMode: Unix.FILE_MODE644, ct: ct)
			.ConfigureAwait(false);

		return await ExecAsync(new[] { "/usr/local/firebird/bin/isql", "-i", scriptFilePath, "-user", _configuration.Username, "-pass", _configuration.Password, _configuration.Database }, ct)
			.ConfigureAwait(false);
	}
}
