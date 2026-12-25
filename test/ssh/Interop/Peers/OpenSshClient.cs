// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text;

using GoldBull.Ssh.Interop.OpenSsh;

namespace GoldBull.Ssh.Interop.Peers;

/// <summary>
/// The OpenSSH client in the container, set up to reach one <see cref="OurServer"/>: a new key of the user, the host keys
/// of that server as the only ones it knows, and strict host key checking.
/// </summary>
/// <remarks>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
internal sealed class OpenSshClient
{
	/// <summary>The key generator options of the key most tests use.</summary>
	public const string ECDSA = "-t ecdsa -b 256";

	private readonly OpenSshServerFixture _container;
	private readonly string _directory;
	private readonly string _target;

	private OpenSshClient(OpenSshServerFixture container, string directory, string machine, int port)
	{
		_container = container;
		_directory = directory;
		_target = $"-p {port} {OpenSshServerFixture.USER_NAME}@{machine}";
		Machine = machine;
		Port = port;
	}

	/// <summary>Gets the name under which the container reaches the server.</summary>
	public string Machine { get; }

	/// <summary>Gets the port of the server.</summary>
	public int Port { get; }

	/// <summary>Gets the directory of the client in the container.</summary>
	public string Directory => _directory;

	/// <summary>Gets the public key of the user, which the server does not know until it is told.</summary>
	public required SshPublicKey PublicKey { get; init; }

	/// <summary>Sets the client up and lets its key in.</summary>
	/// <param name="container">The container that holds the client.</param>
	/// <param name="server">The server it reaches.</param>
	/// <param name="cancellationToken">A token that cancels the set up.</param>
	/// <param name="keyOptions">The options of <c>ssh-keygen</c> for the key of the user.</param>
	/// <param name="allow">Whether the server is told the key.</param>
	/// <returns>The client.</returns>
	public static async Task<OpenSshClient> CreateAsync(
		OpenSshServerFixture container,
		OurServer server,
		CancellationToken cancellationToken,
		string keyOptions = ECDSA,
		bool allow = true)
	{
		string machine = await container.FindThisMachineAsync(server.Port, cancellationToken);
		string known = string.Join("\\n", server.HostKeys.Select(key => $"[{machine}]:{server.Port} {OpenSshServerFixture.Line(key)}"));
		string directory = $"/tmp/interop-{Guid.NewGuid():N}";

		// The askpass program prints the answer the run puts in its environment (ssh(1), SSH_ASKPASS).
		string output = await PrepareAsync(
			container,
			$"mkdir -m 700 {directory} && cd {directory} && ssh-keygen -q -N '' -C interop {keyOptions} -f id"
				+ $" && printf '{known}\\n' > known_hosts && printf '#!/bin/sh\\necho \"$INTEROP_ANSWER\"\\n' > ask && chmod 700 ask && cat id.pub",
			cancellationToken);
		string[] fields = output.Split(' ', 3, StringSplitOptions.TrimEntries);
		OpenSshClient client = new(container, directory, machine, server.Port)
		{
			PublicKey = new SshPublicKey { KeyType = fields[0], Blob = Convert.FromBase64String(fields[1]) },
		};

		if (allow)
		{
			server.Allow(client.PublicKey);
		}

		return client;
	}

	/// <summary>Writes the <c>ssh</c> command that reaches the server.</summary>
	/// <param name="options">Options that come first, so that they win over the ones every run has.</param>
	/// <param name="command">The remote command, with any redirection.</param>
	/// <returns>The command line, to run in the directory of the client.</returns>
	public string Ssh(string options, string command) => $"timeout 90 ssh {options} -F none {Every} {_target} {command}";

	/// <summary>Writes the <c>sftp</c> command that runs a batch file against the server (sftp(1), <c>-b</c>).</summary>
	/// <param name="batch">The batch file.</param>
	/// <returns>The command line.</returns>
	public string Sftp(string batch) => $"timeout 90 sftp -F none {Every} -P {Port} -b {batch} {OpenSshServerFixture.USER_NAME}@{Machine}";

	/// <summary>Writes the <c>scp</c> command that copies to or from the server, which speaks SFTP (scp(1)).</summary>
	/// <param name="arguments">The files; <c>remote:</c> stands for the server.</param>
	/// <returns>The command line.</returns>
	public string Scp(string arguments) =>
		$"timeout 90 scp -F none {Every} -P {Port} "
			+ arguments.Replace("remote:", $"{OpenSshServerFixture.USER_NAME}@{Machine}:", StringComparison.Ordinal);

	// The options every program of the client has.
	private static string Every =>
		"-i id -o IdentitiesOnly=yes -o UserKnownHostsFile=known_hosts -o GlobalKnownHostsFile=/dev/null"
			+ " -o StrictHostKeyChecking=yes -o BatchMode=yes -o ConnectTimeout=15";

	/// <summary>Writes the options and environment that answer a password or a question without a terminal.</summary>
	/// <param name="method">The authentication method.</param>
	/// <returns>The options; the answer is the variable <c>INTEROP_ANSWER</c>.</returns>
	public static string Ask(string method) =>
		$"-o BatchMode=no -o PubkeyAuthentication=no -o PreferredAuthentications={method} -o NumberOfPasswordPrompts=1";

	/// <summary>Runs a script in the directory of the client.</summary>
	/// <param name="script">The script, usually made with <see cref="Ssh"/>.</param>
	/// <param name="cancellationToken">A token that cancels the wait.</param>
	/// <param name="answer">The answer the askpass program gives.</param>
	/// <returns>The standard output and the exit status.</returns>
	public async Task<(string Output, long ExitCode, string Error)> RunAsync(string script, CancellationToken cancellationToken, string? answer = null)
	{
		string environment = answer is null ? string.Empty : $"export SSH_ASKPASS={_directory}/ask SSH_ASKPASS_REQUIRE=force INTEROP_ANSWER='{answer}'; ";
		ExecResult result = await _container.RunAsync($"{environment}cd {_directory} && {script}", cancellationToken);

		return (result.Stdout, result.ExitCode ?? -1, result.Stderr);
	}

	/// <summary>Sends random bytes to <see cref="OurServer.COPY"/> and asserts that they come back unchanged.</summary>
	/// <param name="options">The options of the run.</param>
	/// <param name="length">The number of bytes.</param>
	/// <param name="cancellationToken">A token that cancels the run.</param>
	/// <returns>A task that completes when the bytes are compared.</returns>
	public async Task AssertEchoesAsync(string options, int length, CancellationToken cancellationToken)
	{
		(string output, long exitCode, string error) = await RunAsync(
			$"head -c {length} /dev/urandom > in && {Ssh(options, $"{OurServer.COPY} < in > out")} && cmp in out && echo same",
			cancellationToken);

		AssertSucceeded(exitCode, error);
		Assert.Equal("same", output.Trim());
	}

	/// <summary>Asserts that a run ended with status zero, and shows what it wrote to its error output when it did not.</summary>
	/// <param name="exitCode">The exit status.</param>
	/// <param name="error">The error output.</param>
	public static void AssertSucceeded(long exitCode, string error) =>
		Assert.True(exitCode == 0, new StringBuilder("The client ended with status ").Append(exitCode).AppendLine(".").Append(error).ToString());

	private static async Task<string> PrepareAsync(OpenSshServerFixture container, string script, CancellationToken cancellationToken)
	{
		ExecResult result = await container.RunAsync(script, cancellationToken);
		AssertSucceeded(result.ExitCode ?? -1, result.Stderr);

		return result.Stdout;
	}
}
