// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

namespace GoldBull.Berth.Modules.MsSql;

/// <inheritdoc cref="DockerContainer" />
[PublicAPI]
public sealed class MsSqlContainer : DockerContainer, IDatabaseContainer
{
	private static readonly string[] _findSqlCmdFilePath = ["/bin/sh", "-c", "find /opt/mssql-tools*/bin/sqlcmd -type f -print -quit"];

	private readonly Lazy<Task<string>> _lazySqlCmdFilePath;

	private readonly MsSqlConfiguration _configuration;

	/// <summary>
	/// Initializes a new instance of the <see cref="MsSqlContainer" /> class.
	/// </summary>
	/// <param name="configuration">The container configuration.</param>
	public MsSqlContainer(MsSqlConfiguration configuration)
		: base(configuration)
	{
		_lazySqlCmdFilePath = new Lazy<Task<string>>(FindSqlCmdFilePathAsync);
		_configuration = configuration;
	}

	/// <summary>
	/// Gets the MsSql connection string.
	/// </summary>
	/// <returns>The MsSql connection string.</returns>
	public string GetConnectionString()
	{
		Dictionary<string, string> properties = new()
		{
			{ "Server", Hostname + "," + GetMappedPublicPort(MsSqlBuilder.MS_SQL_PORT) },
			{ "Database", _configuration.Database },
			{ "User Id", _configuration.Username },
			{ "Password", _configuration.Password },
			{ "TrustServerCertificate", bool.TrueString }
		};
		return string.Join(";", properties.Select(property => string.Join("=", property.Key, property.Value)));
	}

	/// <summary>
	/// Gets the <c>sqlcmd</c> utility file path.
	/// </summary>
	/// <remarks>
	/// The file path represents the path from the container, not from the Docker or test host.
	/// </remarks>
	/// <param name="ct">Cancellation token.</param>
	/// <returns>Task that completes when the <c>sqlcmd</c> utility file path has been found.</returns>
	public Task<string> GetSqlCmdFilePathAsync(CancellationToken ct = default) => _lazySqlCmdFilePath.Value.WaitAsync(ct);

	/// <summary>
	/// Executes the SQL script in the MsSql container.
	/// </summary>
	/// <remarks>
	/// The script content is encoded using <see cref="Encoding.Default" />.
	/// </remarks>
	/// <param name="scriptContent">The content of the SQL script to execute.</param>
	/// <param name="ct">Cancellation token.</param>
	/// <returns>Task that completes when the SQL script has been executed.</returns>
	public Task<ExecResult> ExecScriptAsync(string scriptContent, CancellationToken ct = default) => ExecScriptAsync(scriptContent, Encoding.Default, ct);

	/// <summary>
	/// Executes the SQL script in the MsSql container.
	/// </summary>
	/// <param name="scriptContent">The content of the SQL script to execute.</param>
	/// <param name="encoding">The encoding used to write the script content to the container.</param>
	/// <param name="ct">Cancellation token.</param>
	/// <returns>Task that completes when the SQL script has been executed.</returns>
	public async Task<ExecResult> ExecScriptAsync(string scriptContent, Encoding encoding, CancellationToken ct = default)
	{
		ArgumentNullException.ThrowIfNull(encoding);

		string scriptFilePath = string.Join("/", string.Empty, "tmp", Guid.NewGuid().ToString("D"), Path.GetRandomFileName());

		string sqlCmdFilePath = await GetSqlCmdFilePathAsync(ct)
			.ConfigureAwait(false);

		await CopyAsync(encoding.GetBytes(scriptContent), scriptFilePath, fileMode: Unix.FILE_MODE644, ct: ct)
			.ConfigureAwait(false);

		return await ExecAsync([sqlCmdFilePath, "-C", "-b", "-r", "1", "-f", $"i:{encoding.CodePage}", "-U", _configuration.Username, "-P", _configuration.Password, "-d", _configuration.Database, "-i", scriptFilePath], ct)
			.ConfigureAwait(false);
	}

	private async Task<string> FindSqlCmdFilePathAsync()
	{
		ExecResult findSqlCmdFilePathExecResult = await ExecAsync(_findSqlCmdFilePath)
			.ConfigureAwait(false);

		if (findSqlCmdFilePathExecResult.ExitCode == 0)
		{
			return findSqlCmdFilePathExecResult.Stdout.Trim();
		}

		throw new NotSupportedException("The sqlcmd binary could not be found.");
	}
}
