// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Integration.AotSmoke.Steps;

/// <summary>
/// The file transfer seam on the one transport the host can serve: a transfer needs a secure copy channel, so a Telnet device type is refused before any connection is made, for a
/// write and for a read, and the refusal is a classified failure that names the transport and nothing of the request.
/// </summary>
internal static class FilesStep
{
	/// <summary>Runs the step.</summary>
	/// <param name="host">The application.</param>
	/// <param name="cancellationToken">The token that ends the run.</param>
	/// <returns>A task that completes when the step is done.</returns>
	internal static async Task RunAsync(SmokeHost host, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(host);

		SmokeOutput.Section("files");
		INetTillerClient client = host.DefaultClient();
		DeviceTarget target = new(ScriptedTelnetDevice.Host, host.DefaultDevice.Port, "cisco_ios");
		int logins = host.DefaultDevice.Logins.Count;

		byte[] content = [1, 2, 3];
		FileTransferRequest put = new() { Direction = FileTransferDirection.Put, RemotePath = "flash:/uplink.cfg", Content = content };
		FileTransferRequest get = new() { Direction = FileTransferDirection.Get, RemotePath = "flash:/uplink.cfg", LocalPath = "downloaded.cfg" };

		await ReportRefusalAsync("write", () => client.TransferFileAsync(target, put, cancellationToken));
		await ReportRefusalAsync("read", () => client.TransferFileAsync(target, get, cancellationToken));
		SmokeOutput.Check("the refusals opened no connection", host.DefaultDevice.Logins.Count == logins);
	}

	private static async Task ReportRefusalAsync(string what, Func<Task<FileTransferResult>> transfer)
	{
		try
		{
			_ = await transfer();
			SmokeOutput.Fail("a " + what + " over telnet was accepted");
		}
		catch (DeviceUnsupportedException ex)
		{
			SmokeOutput.Fact(what + " over telnet", ex.GetType().Name + ", " + ex.FailureKind + ", retriable: " + SmokeOutput.YesNo(ex.IsRetriable));
			SmokeOutput.Fact("  message", ex.Message);
			SmokeOutput.Check("the refusal of a " + what + " does not quote the remote path", !ex.Message.Contains("uplink", StringComparison.Ordinal));
		}
	}
}
