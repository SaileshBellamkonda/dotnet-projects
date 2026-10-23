// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.TestKit.Fixtures;

namespace GoldBull.NetTiller.Core;

/// <summary>
/// Docker-tier proof, against a real OpenSSH server, that the shell scripts and the SCP commands of a file transfer fail closed: a remote name made of shell syntax is data in every
/// command the transfer runs.
/// </summary>
/// <remarks>
/// <para>
/// The server comes from the shared <see cref="SshTargetFixture"/> (see <see cref="ScpSshIntegrationTests"/> for how it is chosen and what the server needs). The test uploads, so against a bring-your-own
/// host it runs only with <c>NETTILLER_IT_ALLOW_WRITES=1</c>.
/// </para>
/// </remarks>
/// <param name="fixture">The shared SSH server.</param>
[Trait("Category", "Docker")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SuppressMessage("Security", "CA5394:Do not use insecure randomness", Justification = "Seeded pseudo-random data makes the round trip reproducible; nothing here is security related.")]
public sealed class ScpShellSyntaxNamesIntegrationTests(SshTargetFixture fixture) : IDisposable
{
	private const int TIMEOUT_MILLISECONDS = 240_000;

	private readonly List<ServiceProvider> _providers = [];

	private readonly List<TempDirectory> _directories = [];

	/// <inheritdoc/>
	public void Dispose()
	{
		foreach (ServiceProvider provider in _providers)
		{
			provider.Dispose();
		}

		foreach (TempDirectory directory in _directories)
		{
			directory.Dispose();
		}
	}

	private INetTillerClient CreateClient(SshTarget target, Action<NetTillerOptions> configure)
	{
		ServiceProvider provider = IntegrationEnvironment.CreateProvider(
			target,
			options =>
			{
				options.FileTransferTimeout = TimeSpan.FromMinutes(2);
				configure(options);
			});
		_providers.Add(provider);
		return provider.GetRequiredService<INetTillerClient>();
	}

	private static byte[] RandomContent(int length)
	{
		byte[] content = new byte[length];
		new Random(20260925).NextBytes(content);
		return content;
	}

	/// <summary>
	/// Verifies, against a real shell, that names made of shell syntax stay data: a command substitution, backticks, a semicolon, a glob, a leading dash, a dollar variable and a
	/// double quote each upload, are found again by the existence check and the hash, and download byte for byte, and none of them runs anything: the marker file their text would create
	/// is not on the server, and each name is a file of its own in the directory (nothing was split, expanded or globbed).
	/// </summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task TransferFileAsync_WithNamesMadeOfShellSyntax_RunsNothingAndKeepsEachNameWhole()
	{
		// Arrange
		SshTarget target = await fixture.RequireAsync(writes: true);
		TempDirectory root = new();
		_directories.Add(root);
		INetTillerClient client = CreateClient(target, o => o.FileTransferRoot = root.Path);
		string directory = $"/tmp/nettiller-scp-{Guid.NewGuid():N}";
		string marker = $"{directory}/PWNED";
		string[] names =
		[
			"$(touch PWNED)",
			"`touch PWNED`",
			"a; touch PWNED; b",
			"x && touch PWNED",
			"*",
			"-rf",
			"$HOME",
			"say \"hi\" | touch PWNED",
			"two  spaces  and trailing ",
		];
		await client.SendCommandAsync(target.ToDeviceTarget(), $"mkdir '{directory}'", cancellationToken: TestContext.Current.CancellationToken);

		try
		{
			// Act
			List<(string Name, FileTransferResult First, FileTransferResult Repeated, FileTransferResult Download)> results = [];
			for (int index = 0; index < names.Length; index++)
			{
				string remotePath = $"{directory}/{names[index]}";
				byte[] content = RandomContent(1024 + index);
				FileTransferRequest put = new() { Direction = FileTransferDirection.Put, RemotePath = remotePath, Content = content };
				FileTransferResult first = await client.TransferFileAsync(target.ToDeviceTarget(), put, TestContext.Current.CancellationToken);
				FileTransferResult repeated = await client.TransferFileAsync(target.ToDeviceTarget(), put, TestContext.Current.CancellationToken);
				FileTransferResult download = await client.TransferFileAsync(
					target.ToDeviceTarget(),
					new FileTransferRequest { Direction = FileTransferDirection.Get, RemotePath = remotePath, LocalPath = $"adversarial-{index}.bin" },
					TestContext.Current.CancellationToken);
				results.Add((names[index], first, repeated, download));
				Assert.Equal(content, await File.ReadAllBytesAsync(root.Combine($"adversarial-{index}.bin"), TestContext.Current.CancellationToken));
			}

			DeviceFileTransferException newline = await Assert.ThrowsAsync<DeviceFileTransferException>(
				() => client.TransferFileAsync(
					target.ToDeviceTarget(),
					new FileTransferRequest { Direction = FileTransferDirection.Put, RemotePath = $"{directory}/a\nb", Content = new byte[1] },
					TestContext.Current.CancellationToken));
			CommandResult listing = await client.SendCommandAsync(target.ToDeviceTarget(), $"ls -1A '{directory}' | wc -l", cancellationToken: TestContext.Current.CancellationToken);
			CommandResult markerCheck = await client.SendCommandAsync(
				target.ToDeviceTarget(),
				$"if [ -e '{marker}' ]; then echo MARKER-PRESENT; else echo MARKER-ABSENT; fi",
				cancellationToken: TestContext.Current.CancellationToken);

			// Assert
			foreach ((string name, FileTransferResult first, FileTransferResult repeated, FileTransferResult download) in results)
			{
				Assert.True(first.Verified, name);
				Assert.False(first.Skipped, name);
				Assert.True(repeated.Skipped, name);
				Assert.True(download.Verified, name);
			}

			Assert.Contains("control character", newline.Message, StringComparison.Ordinal);
			Assert.DoesNotContain(directory, newline.Message, StringComparison.Ordinal);
			Assert.Contains("MARKER-ABSENT", markerCheck.Output, StringComparison.Ordinal);
			Assert.Equal(names.Length.ToString(CultureInfo.InvariantCulture), listing.Output.Trim());
		}
		finally
		{
			await client.SendCommandAsync(target.ToDeviceTarget(), $"rm -rf '{directory}'", cancellationToken: CancellationToken.None);
		}
	}
}
