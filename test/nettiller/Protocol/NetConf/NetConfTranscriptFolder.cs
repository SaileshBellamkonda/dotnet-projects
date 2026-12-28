// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Protocol.NetConf;

/// <summary>A temporary folder that the file sink of a host writes its transcripts to, and what a test reads from it.</summary>
internal sealed class NetConfTranscriptFolder : IDisposable
{
	private readonly DirectoryInfo _directory = Directory.CreateTempSubdirectory("netconf-transcripts-");

	internal static DeviceTarget Target { get; } =
		new("device.invalid") { DeviceType = "generic", Credentials = new("netops") { ClientCertificatePem = "certificate", ClientCertificateKeyPem = "key" } };

	internal ServiceProvider Provider(INetConfConnector connector, ListLoggerProvider? log = null)
	{
		ServiceCollection services = new();
		_ = services.AddSingleton(connector);
		_ = services.AddNetTiller(options =>
		{
			options.DeviceType = "generic";
			options.SessionLogDirectory = _directory.FullName;
		}).UseNetConfProtocol();
		if (log is not null)
		{
			_ = services.AddLogging(log);
		}

		return services.BuildServiceProvider();
	}

	internal FileInfo[] Files() => _directory.GetFiles("*", SearchOption.AllDirectories);

	internal async Task<string> TextAsync(CancellationToken cancellationToken)
	{
		List<string> texts = [];
		foreach (FileInfo file in Files())
		{
			texts.Add(await File.ReadAllTextAsync(file.FullName, cancellationToken).ConfigureAwait(false));
		}

		return string.Join('\n', texts);
	}

	// The entries of every transcript, in the order the files were opened.
	internal async Task<List<TranscriptEntry>> EntriesAsync(CancellationToken cancellationToken)
	{
		List<TranscriptEntry> entries = [];
		foreach (FileInfo file in Files().OrderBy(static file => file.Name, StringComparer.Ordinal))
		{
			using StreamReader reader = file.OpenText();
			entries.AddRange((await TranscriptReader.ReadAsync(reader, cancellationToken).ConfigureAwait(false)).Entries);
		}

		return entries;
	}

	internal async Task<List<TranscriptEntry>> MessagesAsync(CancellationToken cancellationToken) =>
		[.. (await EntriesAsync(cancellationToken).ConfigureAwait(false)).Where(static entry => entry.Direction is TranscriptDirection.Write or TranscriptDirection.Read)];

	public void Dispose() => _directory.Delete(recursive: true);
}
