// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.TestKit.Fixtures;

/// <summary>
/// The pure part of <see cref="SshLab"/>: the paths of the <c>linuxserver/openssh-server</c> image, the shell scripts that change its state, and the parsers of what it prints. Nothing here touches Docker,
/// so the scripts and parsers have hermetic tests (<c>SshLabScriptsTests</c>), and the Docker-backed part only has to run them.
/// </summary>
/// <remarks>
/// The facts behind the constants were observed on the image the tier pins (<c>10.3_p1-r1-ls237</c>): <c>sshd</c> runs as the unprivileged user <c>nt</c> (<c>/usr/sbin/sshd.pam</c>, one
/// <c>sshd-session.pam</c> process per connection), reads <c>/config/sshd/sshd_config</c> and serves the host keys in <c>/config/ssh_host_keys</c> (not <c>/etc/ssh</c>), writes the PID of the listener
/// to <c>/config/sshd.pid</c> and logs through <c>s6-log</c> to <c>/config/logs/openssh/current</c>.
/// </remarks>
internal static partial class SshLabScripts
{
	/// <summary>The unprivileged account <c>sshd</c> runs as and that the tests log in with.</summary>
	internal const string USER = "nt";

	/// <summary>The group of <see cref="USER"/>, which can read <c>/etc/shadow</c> (the file is <c>root:users</c>, mode 640).</summary>
	internal const string GROUP = "users";

	/// <summary>The port <c>sshd</c> listens on inside the container.</summary>
	internal const int SSH_PORT = 2222;

	/// <summary>The configuration file <c>sshd</c> reads.</summary>
	internal const string CONFIG_FILE = "/config/sshd/sshd_config";

	/// <summary>The directory <c>sshd</c> serves its host keys from.</summary>
	internal const string HOST_KEY_DIRECTORY = "/config/ssh_host_keys";

	/// <summary>The file holding the PID of the <c>sshd</c> listener.</summary>
	internal const string PID_FILE = "/config/sshd.pid";

	/// <summary>The log <c>sshd</c> writes (<c>-e</c> sends it to <c>s6-log</c>).</summary>
	internal const string LOG_FILE = "/config/logs/openssh/current";

	/// <summary>The <c>authorized_keys</c> file of <see cref="USER"/> (<c>AuthorizedKeysFile .ssh/authorized_keys</c> relative to the home directory <c>/config</c>).</summary>
	internal const string AUTHORIZED_KEYS = "/config/.ssh/authorized_keys";

	/// <summary>The shadow file that holds the password of <see cref="USER"/>.</summary>
	internal const string SHADOW_FILE = "/etc/shadow";

	/// <summary>The directory inside the container where the lab keeps its backup of the original state and the client keys it generates.</summary>
	internal const string LAB_DIRECTORY = "/tmp/nt-lab";

	/// <summary>How many seconds a connection held by <see cref="HoldPreAuthConnectionScript"/> lives if nobody releases it (a safety net; the lab releases it explicitly).</summary>
	internal const int HOLD_SECONDS = 300;

	/// <summary>The log line <c>sshd</c> prints every time its listener (re)starts: once at start, once after every <c>SIGHUP</c>.</summary>
	internal const string LISTENING_PATTERN = "Server listening on 0\\.0\\.0\\.0 port 2222";

	/// <summary>The host key types the image generates, with the file stem of each.</summary>
	internal static readonly string[] HostKeyTypes = ["ed25519", "rsa", "ecdsa"];

	/// <summary>Quotes a value for a POSIX shell: single quotes, with every embedded single quote closed, escaped and reopened.</summary>
	/// <param name="value">The value.</param>
	/// <returns>The quoted value.</returns>
	internal static string Quote(string value)
	{
		ArgumentNullException.ThrowIfNull(value);

		return "'" + value.Replace("'", "'\\''", StringComparison.Ordinal) + "'";
	}

	/// <summary>
	/// Extracts the SHA-256 fingerprint from <c>ssh-keygen -l</c> output (<c>256 SHA256:abc... comment (ED25519)</c>).
	/// </summary>
	/// <param name="output">The output of <c>ssh-keygen -l</c>; it may hold more than one line, the first fingerprint wins.</param>
	/// <returns>The 43-character unpadded base64 fingerprint without the <c>SHA256:</c> prefix, or <see langword="null"/> when the output holds none.</returns>
	internal static string? ParseFingerprint(string? output)
	{
		if (string.IsNullOrWhiteSpace(output))
		{
			return null;
		}

		Match match = FingerprintExpression().Match(output);
		return match.Success ? match.Groups[1].Value : null;
	}

	/// <summary>
	/// Builds the <c>sshd_config</c> a test runs with: the directives it wants, then the original file. <c>sshd</c> takes the first value it reads for a keyword, so putting the directives first overrides
	/// the original without having to edit its lines (and a directive that is not in the original works the same way).
	/// </summary>
	/// <param name="original">The original configuration text.</param>
	/// <param name="directives">The directives, each one line such as <c>PasswordAuthentication no</c>.</param>
	/// <returns>The configuration text.</returns>
	internal static string ComposeSshdConfig(string original, IEnumerable<string> directives)
	{
		ArgumentNullException.ThrowIfNull(original);
		ArgumentNullException.ThrowIfNull(directives);

		StringBuilder text = new();
		_ = text.Append("# nt-lab: directives of the running test (sshd keeps the first value of a keyword), then the original file.\n");
		foreach (string directive in directives)
		{
			if (string.IsNullOrWhiteSpace(directive) || directive.Any(static c => c is '\r' or '\n' or '\0'))
			{
				throw new ArgumentException("An sshd directive must be one non-blank line.", nameof(directives));
			}

			_ = text.Append(directive.Trim()).Append('\n');
		}

		_ = text.Append(original.Replace("\r\n", "\n", StringComparison.Ordinal));
		if (text[^1] != '\n')
		{
			_ = text.Append('\n');
		}

		return text.ToString();
	}

	/// <summary>
	/// Marks the password of an account as expired: sets the "last changed" field of its <c>/etc/shadow</c> line to <c>0</c>, which means the password must be changed at the next login.
	/// </summary>
	/// <param name="shadow">The text of <c>/etc/shadow</c>.</param>
	/// <param name="user">The account.</param>
	/// <returns>The new text; every other line is unchanged.</returns>
	/// <exception cref="InvalidOperationException">The account has no line, or its line does not have the nine shadow fields.</exception>
	internal static string ExpireShadowEntry(string shadow, string user)
	{
		ArgumentNullException.ThrowIfNull(shadow);
		ArgumentException.ThrowIfNullOrWhiteSpace(user);

		string[] lines = shadow.Split('\n');
		bool found = false;
		for (int index = 0; index < lines.Length; index++)
		{
			string[] fields = lines[index].Split(':');
			if (fields.Length == 0 || !string.Equals(fields[0], user, StringComparison.Ordinal))
			{
				continue;
			}

			if (fields.Length != 9)
			{
				throw new InvalidOperationException($"The shadow line of '{user}' has {fields.Length.ToString(CultureInfo.InvariantCulture)} fields, not 9.");
			}

			fields[2] = "0";
			lines[index] = string.Join(':', fields);
			found = true;
		}

		return found ? string.Join('\n', lines) : throw new InvalidOperationException($"There is no shadow line for '{user}'.");
	}

	/// <summary>Builds the script that replaces the host keys of the given types with new ones and gives them to the account <c>sshd</c> runs as (it cannot read them otherwise).</summary>
	/// <param name="types">The key types to replace, each one of <see cref="HostKeyTypes"/>.</param>
	/// <returns>The script.</returns>
	internal static string RotateHostKeysScript(IReadOnlyCollection<string> types)
	{
		ArgumentNullException.ThrowIfNull(types);
		if (types.Count == 0)
		{
			throw new ArgumentException("At least one host key type is needed.", nameof(types));
		}

		StringBuilder script = new();
		_ = script.Append(CultureInfo.InvariantCulture, $"cd {HOST_KEY_DIRECTORY}");
		foreach (string type in types)
		{
			RequireKnownType(type);
			_ = script.Append(CultureInfo.InvariantCulture, $" && rm -f ssh_host_{type}_key ssh_host_{type}_key.pub && ssh-keygen -q -t {type}{(type == "rsa" ? " -b 2048" : string.Empty)} -N '' -f ssh_host_{type}_key");
		}

		_ = script.Append(CultureInfo.InvariantCulture, $" && chown {USER}:{GROUP} ssh_host_*");
		return script.ToString();
	}

	/// <summary>Builds the script that sets the password of the account.</summary>
	/// <param name="password">The new password.</param>
	/// <returns>The script (<c>chpasswd</c>, which keeps the owner and mode of <c>/etc/shadow</c>).</returns>
	internal static string SetPasswordScript(string password)
	{
		ArgumentException.ThrowIfNullOrEmpty(password);

		return $"printf '%s\\n' {Quote($"{USER}:{password}")} | chpasswd";
	}

	/// <summary>Builds the script that generates a client key pair and authorizes its public half for the account.</summary>
	/// <param name="type">The key type: <c>ed25519</c>, <c>ecdsa</c> or <c>rsa</c>.</param>
	/// <param name="passphrase">The passphrase that protects the private key, or <see langword="null"/> for none (<c>ssh-keygen</c> wants at least five characters).</param>
	/// <param name="pem">Whether the private key is written in the traditional PEM format (<c>-----BEGIN RSA PRIVATE KEY-----</c>) and not in the OpenSSH format.</param>
	/// <param name="name">The file name of the key inside <see cref="LAB_DIRECTORY"/>.</param>
	/// <returns>The script; it prints the private key, a line with <c>----</c>, the public key and the fingerprint line of <c>ssh-keygen -l</c>.</returns>
	internal static string GenerateClientKeyScript(string type, string? passphrase, bool pem, string name)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(type);
		ArgumentException.ThrowIfNullOrWhiteSpace(name);
		if (type is not ("ed25519" or "ecdsa" or "rsa"))
		{
			throw new ArgumentException($"Unsupported client key type '{type}'.", nameof(type));
		}

		if (name.Any(static c => !char.IsAsciiLetterOrDigit(c) && c != '-'))
		{
			throw new ArgumentException("The key name may hold letters, digits and hyphens only.", nameof(name));
		}

		string file = $"{LAB_DIRECTORY}/keys/{name}";
		string format = pem ? " -m PEM" : string.Empty;
		string size = type == "rsa" ? " -b 2048" : string.Empty;
		return $"mkdir -p {LAB_DIRECTORY}/keys && ssh-keygen -q -t {type}{size}{format} -N {Quote(passphrase ?? string.Empty)} -C nt-lab-{name} -f {file} "
			+ $"&& mkdir -p /config/.ssh && cat {file}.pub >> {AUTHORIZED_KEYS} && chown {USER}:{GROUP} /config/.ssh {AUTHORIZED_KEYS} && chmod 700 /config/.ssh && chmod 600 {AUTHORIZED_KEYS} "
			+ $"&& cat {file} && echo ---- && cat {file}.pub && ssh-keygen -lf {file}.pub";
	}

	/// <summary>Splits the output of <see cref="GenerateClientKeyScript"/> into its parts.</summary>
	/// <param name="output">The script output.</param>
	/// <returns>The private key, the public key line and the fingerprint.</returns>
	/// <exception cref="InvalidOperationException">The output does not have the expected shape.</exception>
	internal static (string PrivateKey, string PublicKey, string Fingerprint) ParseGeneratedKey(string output)
	{
		ArgumentNullException.ThrowIfNull(output);

		string normalized = output.Replace("\r\n", "\n", StringComparison.Ordinal);
		int separator = normalized.IndexOf("\n----\n", StringComparison.Ordinal);
		if (separator < 0)
		{
			throw new InvalidOperationException("The key generation output has no separator.");
		}

		string privateKey = normalized[..separator].TrimEnd('\n') + "\n";
		string[] rest = normalized[(separator + "\n----\n".Length)..].Split('\n', StringSplitOptions.RemoveEmptyEntries);
		if (rest.Length < 2 || ParseFingerprint(rest[1]) is not { } fingerprint)
		{
			throw new InvalidOperationException("The key generation output has no public key and fingerprint.");
		}

		return (privateKey, rest[0].Trim(), fingerprint);
	}

	/// <summary>
	/// Builds the script that opens one connection to the <c>sshd</c> listener, sends nothing and keeps it open (for <see cref="HOLD_SECONDS"/> seconds at most, or until <see cref="ReleasePreAuthConnectionsScript"/>
	/// runs): the connection stays in the pre-authentication state, which is what <c>MaxStartups</c> counts. The whole pipeline runs detached with its output discarded, so the command returns at once.
	/// </summary>
	/// <returns>The script.</returns>
	internal static string HoldPreAuthConnectionScript() =>
		string.Create(CultureInfo.InvariantCulture, $"( sleep {HOLD_SECONDS} | nc 127.0.0.1 {SSH_PORT} ) >/dev/null 2>&1 &");

	/// <summary>Builds the script that ends every connection <see cref="HoldPreAuthConnectionScript"/> started. The patterns are anchored, so they cannot match the shell that runs the script.</summary>
	/// <returns>The script; it succeeds whether or not a connection was held.</returns>
	internal static string ReleasePreAuthConnectionsScript() =>
		string.Create(CultureInfo.InvariantCulture, $"pkill -f '^nc 127\\.0\\.0\\.1 {SSH_PORT}$'; pkill -f '^sleep {HOLD_SECONDS}$'; true");

	/// <summary>Builds the script that prints the process title of the <c>sshd</c> listener, which carries the number of connections that have not authenticated yet (<c>[listener] 1 of 10-100 startups</c>).</summary>
	/// <returns>The script.</returns>
	internal static string ReadListenerTitleScript() => $"tr '\\0' ' ' < /proc/$(cat {PID_FILE})/cmdline";

	/// <summary>Reads the number of unauthenticated connections out of the process title of the <c>sshd</c> listener.</summary>
	/// <param name="title">The title, as <see cref="ReadListenerTitleScript"/> prints it.</param>
	/// <returns>The number of connections that have not authenticated yet, or <see langword="null"/> when the title does not carry it.</returns>
	internal static int? ParsePendingStartups(string? title)
	{
		if (string.IsNullOrWhiteSpace(title))
		{
			return null;
		}

		Match match = PendingStartupsExpression().Match(title);
		return match.Success ? int.Parse(match.Groups[1].Value, NumberStyles.None, CultureInfo.InvariantCulture) : null;
	}

	private static void RequireKnownType(string type)
	{
		if (Array.IndexOf(HostKeyTypes, type) < 0)
		{
			throw new ArgumentException($"Unsupported host key type '{type}'.", nameof(type));
		}
	}

	[GeneratedRegex("SHA256:([A-Za-z0-9+/]{43})", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 2000)]
	private static partial Regex FingerprintExpression();

	[GeneratedRegex("\\[listener\\] (\\d+) of \\d+-\\d+ startups", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 2000)]
	private static partial Regex PendingStartupsExpression();
}
