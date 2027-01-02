// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.RegularExpressions;

namespace GoldBull.Workflow.Steps.PowerShell.Internal;

/// <summary>Reads and checks the settings of a connection of type <c>pssh</c> or <c>winrm</c>.</summary>
/// <param name="secrets">Reads the settings that may be secret references.</param>
/// <param name="launcher">Says which platform the worker runs on.</param>
/// <remarks>No message quotes a value, which can come from a secret.</remarks>
internal sealed partial class PowerShellTargetReader(IConnectionSecrets secrets, PowerShellLauncher launcher)
{
	/// <summary>Reads a target, and refuses one that cannot be used on this worker or with these hosts.</summary>
	/// <param name="connection">The connection, which the caller has been allowed to use.</param>
	/// <param name="allowedHosts">The hosts that may be named.</param>
	/// <param name="cancellationToken">A token that cancels the reading of secrets.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the target.</returns>
	/// <exception cref="InvalidOperationException">The type, the platform, the host or a setting is refused.</exception>
	public async Task<PowerShellTarget> ReadAsync(ConnectionDefinition connection, IList<string> allowedHosts, CancellationToken cancellationToken)
	{
		bool ssh = string.Equals(connection.Type, PowerShellTarget.SSH_TYPE, StringComparison.OrdinalIgnoreCase);
		if (!ssh && !string.Equals(connection.Type, PowerShellTarget.WINRM_TYPE, StringComparison.OrdinalIgnoreCase))
		{
			throw new InvalidOperationException($"The connection '{connection.Name}' is not of the type 'pssh' or 'winrm'.");
		}

		if (!ssh && !launcher.IsWindows())
		{
			throw new InvalidOperationException(
				$"The connection '{connection.Name}' is of the type 'winrm', which works from a Windows worker only. Use SSH: a connection of the type 'pssh'.");
		}

		List<string> forms = [];
		string host = await RequireAsync(connection, "Host", forms, cancellationToken).ConfigureAwait(false);

		// The host goes into the arguments of ssh, where "-o..." would be an option and "user@host:port" would be parsed
		if (!HostName().IsMatch(host))
		{
			throw new InvalidOperationException($"The setting 'Host' of the connection '{connection.Name}' is not a host name or an address.");
		}

		if (!allowedHosts.Contains(host, StringComparer.OrdinalIgnoreCase))
		{
			throw new InvalidOperationException($"The host of the connection '{connection.Name}' is not in AllowedHosts.");
		}

		string userName = await RequireAsync(connection, "Auth:UserName", forms, cancellationToken).ConfigureAwait(false);
		if (!UserName().IsMatch(userName))
		{
			throw new InvalidOperationException($"The setting 'Auth:UserName' of the connection '{connection.Name}' is not a user name.");
		}

		PowerShellTarget target = new()
		{
			Type = ssh ? PowerShellTarget.SSH_TYPE : PowerShellTarget.WINRM_TYPE,
			Host = host,
			UserName = userName,
			SecretForms = forms,
		};

		if (ssh)
		{
			if (connection.GetOptional("Auth:Password") is not null)
			{
				throw new InvalidOperationException(
					$"The connection '{connection.Name}' has a password, which PowerShell SSH remoting cannot take. Use the setting 'KeyFile'.");
			}

			return target with
			{
				Port = await PortAsync(connection, 22, cancellationToken).ConfigureAwait(false),
				KeyFile = await FileAsync(connection, "KeyFile", forms, cancellationToken).ConfigureAwait(false),
				KnownHostsFile = await KnownHostsAsync(connection, forms, cancellationToken).ConfigureAwait(false),
			};
		}

		bool useSsl = connection.GetBoolean("UseSsl", defaultValue: true);
		string password = await secrets.ReadAsync(connection, "Auth:Password", cancellationToken).ConfigureAwait(false)
			?? throw new InvalidOperationException($"The connection '{connection.Name}' has no setting 'Auth:Password'.");
		forms.Add(password);

		return target with
		{
			Port = await PortAsync(connection, useSsl ? 5986 : 5985, cancellationToken).ConfigureAwait(false),
			Password = password,
			UseSsl = useSsl,
		};
	}

	// ssh splits a known hosts setting at spaces and expands % and $, so a path with one of them would name other files
	private async Task<string> KnownHostsAsync(ConnectionDefinition connection, List<string> forms, CancellationToken cancellationToken)
	{
		string path = await FileAsync(connection, "KnownHostsFile", forms, cancellationToken).ConfigureAwait(false);
		return path.Any(static character => char.IsWhiteSpace(character) || character is '"' or '\'' or '%' or '$' or '*' or '?')
			? throw new InvalidOperationException(
				$"The setting 'KnownHostsFile' of the connection '{connection.Name}' must hold no space, quote, '%', '$' or wildcard.")
			: path;
	}

	private async Task<string> FileAsync(ConnectionDefinition connection, string key, List<string> forms, CancellationToken cancellationToken)
	{
		string path = await RequireAsync(connection, key, forms, cancellationToken).ConfigureAwait(false);
		return Path.IsPathFullyQualified(path) && File.Exists(path)
			? path
			: throw new InvalidOperationException($"The setting '{key}' of the connection '{connection.Name}' is not the absolute path of a file that exists.");
	}

	private async Task<int> PortAsync(ConnectionDefinition connection, int fallback, CancellationToken cancellationToken)
	{
		string? setting = await secrets.ReadAsync(connection, "Port", cancellationToken).ConfigureAwait(false);
		if (setting is null)
		{
			return fallback;
		}

		return int.TryParse(setting, NumberStyles.None, CultureInfo.InvariantCulture, out int port) && port is >= 1 and <= 65535
			? port
			: throw new InvalidOperationException($"The setting 'Port' of the connection '{connection.Name}' is not a port number.");
	}

	private async Task<string> RequireAsync(ConnectionDefinition connection, string key, List<string> forms, CancellationToken cancellationToken)
	{
		string value = await secrets.ReadAsync(connection, key, cancellationToken).ConfigureAwait(false)
			?? throw new InvalidOperationException($"The connection '{connection.Name}' has no setting '{key}'.");
		if (connection.GetRequired(key).StartsWith(PowerShellSteps.SECRET_MARKER, StringComparison.Ordinal))
		{
			forms.Add(value);
		}

		return value;
	}

	[GeneratedRegex(@"^[A-Za-z0-9\[_:][A-Za-z0-9\[\]_.:-]*\z", RegexOptions.CultureInvariant)]
	private static partial Regex HostName();

	[GeneratedRegex(@"^[A-Za-z0-9_][A-Za-z0-9_.\\$-]*\z", RegexOptions.CultureInvariant)]
	private static partial Regex UserName();
}
