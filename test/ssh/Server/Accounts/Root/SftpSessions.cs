// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Runtime.Versioning;
using System.Text;

using GoldBull.Ssh.Server.Authorization;
using GoldBull.Ssh.Server.Features;
using GoldBull.Ssh.Server.Policy;
using GoldBull.Ssh.Sftp.Client;
using GoldBull.Ssh.Sftp.FileSystem;
using GoldBull.Ssh.Sftp.Models;
using GoldBull.Ssh.Sftp.Server;

namespace GoldBull.Ssh.Server.Accounts.Root;

/// <summary>A server with accounts that serves SFTP, its path rules, and clients of it.</summary>
/// <remarks>Specification: none (GoldBull design).</remarks>
[SupportedOSPlatform("linux")]
internal static class SftpSessions
{
	/// <summary>Starts a server whose network and account processes serve SFTP too.</summary>
	/// <param name="policy">The path policy of the server, which the monitor alone has.</param>
	/// <param name="more">Further registrations of the server.</param>
	/// <param name="configure">Changes the SFTP settings of the server.</param>
	public static Task<LoginServer> StartAsync(
		ISshPathPolicy? policy = null,
		Action<ISshServerBuilder>? more = null,
		Action<SshSftpServerOptions>? configure = null) =>
		LoginServer.StartAsync(
			more: builder =>
			{
				builder.ConfigureChannels(channels => channels.AddSftpServer("test", options =>
				{
					options.Enabled = true;
					configure?.Invoke(options);
				}));
				builder.AddPathPolicy("test", "test", policy ?? new Rules());
				more?.Invoke(builder);
			},
			childOptions: ["--sftp"]);

	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The caller disposes the client.")]
	public static async Task<ISshSftpClient> OpenAsync(LoginServer server, string user = PamSessions.USER)
	{
		ISshConnection connection = await UserSessions.LoginAsync(server, user);

		return await new SshSftpClientFactory(new SshSftpClientOptions { Enabled = true }).OpenAsync(connection, TestContext.Current.CancellationToken);
	}

	public static async Task WriteAsync(ISshSftpClient client, string path, string content)
	{
		await using ISshSftpFile file = await client.OpenFileAsync(
			path,
			new SshSftpOpenRequest { Access = SshSftpAccessModes.Write, Disposition = SshSftpOpenDisposition.CreateOrTruncate },
			TestContext.Current.CancellationToken);
		await file.WriteAsync(0, Encoding.UTF8.GetBytes(content), TestContext.Current.CancellationToken);
	}

	public static async Task<string> ReadAsync(ISshSftpClient client, string path)
	{
		await using ISshSftpFile file = await client.OpenFileAsync(
			path,
			new SshSftpOpenRequest { Access = SshSftpAccessModes.Read, Disposition = SshSftpOpenDisposition.OpenExisting },
			TestContext.Current.CancellationToken);
		byte[] buffer = new byte[1024];
		int read = await file.ReadAsync(0, buffer, TestContext.Current.CancellationToken);

		return Encoding.UTF8.GetString(buffer, 0, read);
	}

	public static async Task<SshSftpStatusCode> StatusAsync(Func<Task> operation) =>
		(await Assert.ThrowsAsync<SshSftpException>(operation)).Status;

	/// <summary>Gets the owner of a file as the system says it, not as the server does.</summary>
	public static async Task<string> OwnerAsync(string path)
	{
		using Process process = Process.Start(new ProcessStartInfo("/usr/bin/stat", ["-c", "%U", path]) { RedirectStandardOutput = true })!;
		string owner = await process.StandardOutput.ReadToEndAsync(TestContext.Current.CancellationToken);
		await process.WaitForExitAsync(TestContext.Current.CancellationToken);

		return owner.Trim();
	}

	/// <summary>Allows everything but what holds "denied" in a name; a name with "asked" needs an approval.</summary>
	internal sealed class Rules : ISshPathPolicy
	{
		public ValueTask<SshAuthorizationDecision> AuthorizeAsync(SshPathRequest request, CancellationToken cancellationToken = default) =>
			ValueTask.FromResult(request.Path.Contains("denied", StringComparison.Ordinal) ? SshAuthorizationDecision.Deny
				: request.Path.Contains("asked", StringComparison.Ordinal) ? SshAuthorizationDecision.RequireApproval
				: SshAuthorizationDecision.Allow);
	}
}
