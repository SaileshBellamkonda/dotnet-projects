// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Runtime.CompilerServices;
using System.Security.Cryptography;

namespace GoldBull.NetTiller.ArchiveAndCompliance;

/// <summary>Entry point of the archive sample: capture configurations, report drift and check them against a rule pack.</summary>
[SuppressMessage("Globalization", "CA1303:Do not pass literals as localized parameters", Justification = "A console sample prints English text.")]
internal static class Program
{
	private const string KEY = "edge-1";

	private const string COMPLIANT =
		"hostname edge-1\n"
		+ "enable secret 9 $9$sample$notarealhash\n"
		+ "ip ssh version 2\n"
		+ "logging host 192.0.2.10\n"
		+ "line vty 0 4\n"
		+ " transport input ssh\n"
		+ "end";

	// What somebody changed by hand: SSH version 2 and the log server are gone, and every protocol, Telnet included, is allowed.
	private const string CHANGED =
		"hostname edge-1\n"
		+ "enable secret 9 $9$sample$notarealhash\n"
		+ "line vty 0 4\n"
		+ " transport input all\n"
		+ "end";

	private static async Task<int> Main()
	{
		using CancellationTokenSource limit = new(TimeSpan.FromMinutes(1));
		DirectoryInfo directory = Directory.CreateTempSubdirectory("nettiller-archive-");
		try
		{
			return await RunAsync(directory.FullName, limit.Token).ConfigureAwait(false) ? 0 : 1;
		}
		catch (Exception exception) when (exception is NetTillerException or InvalidOperationException or IOException or InvalidDataException or System.ComponentModel.Win32Exception)
		{
			await Console.Error.WriteLineAsync($"{exception.GetType().Name}: {exception.Message}").ConfigureAwait(false);
			return 1;
		}
		finally
		{
			Delete(directory);
		}
	}

	private static async Task<bool> RunAsync(string root, CancellationToken cancellationToken = default)
	{
		// An in-memory Cisco IOS device: the setup commands of the driver are answered with nothing.
		LoopbackDevice device = new LoopbackDevice("edge-1#")
			.Respond("terminal width 511", string.Empty)
			.Respond("terminal length 0", string.Empty)
			.Respond("show running-config", COMPLIANT);

		ServiceCollection services = new();
		_ = services
			.AddNetTiller(static options => options.DeviceType = "cisco_ios")
			.UseSampleProtocol(device)
			.ConfigureDrivers(static drivers => drivers.AddCiscoIosDriver())
			.UseGitArchive(Path.Combine(root, "archive"), static options => options.HashKey = RandomNumberGenerator.GetBytes(32));

		ServiceProvider provider = services.BuildServiceProvider();
		await using ConfiguredAsyncDisposable disposal = provider.ConfigureAwait(false);

		INetTillerClient client = provider.GetRequiredService<INetTillerClient>();
		ConfigArchiver archiver = provider.GetRequiredService<ConfigArchiver>();
		ConfigDriftAnalyzer analyzer = provider.GetRequiredService<ConfigDriftAnalyzer>();
		IConfigArchiveStore store = provider.GetRequiredService<IConfigArchiveStore>();
		DeviceTarget target = new("edge-1.example.com", 4000, Name: KEY, DeviceKey: KEY);

		// The configuration that the device is meant to have.
		string intendedDirectory = Directory.CreateDirectory(Path.Combine(root, "intended")).FullName;
		await File.WriteAllTextAsync(Path.Combine(intendedDirectory, $"{KEY}.cfg"), COMPLIANT, cancellationToken).ConfigureAwait(false);

		Console.WriteLine("1. Capture the configuration twice: the second capture finds no change.");
		ConfigArchiveAddResult first = await archiver.CaptureAsync(client, target, cancellationToken: cancellationToken).ConfigureAwait(false);
		ConfigArchiveAddResult again = await archiver.CaptureAsync(client, target, cancellationToken: cancellationToken).ConfigureAwait(false);
		Console.WriteLine($"   {first.Status}, then {again.Status}");

		Console.WriteLine("2. The device changes, and the next capture keeps a new version.");
		_ = device.Respond("show running-config", CHANGED);
		ConfigArchiveAddResult changed = await archiver.CaptureAsync(client, target, cancellationToken: cancellationToken).ConfigureAwait(false);
		Console.WriteLine($"   {changed.Status}");

		Console.WriteLine("3. Drift against the previous version and against the intended configuration.");
		ConfigDriftReport previous = await analyzer.ReportAsync(cancellationToken: cancellationToken).ConfigureAwait(false);
		ConfigDriftReport intended = await analyzer.ReportAsync(intended: new FileIntendedConfigSource(intendedDirectory), cancellationToken: cancellationToken).ConfigureAwait(false);
		Console.WriteLine(previous.ToMarkdown());
		Console.WriteLine(intended.ToMarkdown());

		Console.WriteLine("4. Check the latest version against the rule pack.");
		FileStream rules = File.OpenRead(Path.Combine(AppContext.BaseDirectory, "rules.json"));
		await using ConfiguredAsyncDisposable rulesRelease = rules.ConfigureAwait(false);
		ComplianceRulePack pack = ComplianceRulePackLoader.Load(rules);
		ConfigArchiveVersion version = await store.GetLatestAsync(KEY, ConfigSource.Running, cancellationToken).ConfigureAwait(false)
			?? throw new InvalidOperationException("The archive holds no version.");
		ComplianceDeviceReport deviceReport = ComplianceEvaluator.Evaluate(version, new ComplianceDeviceFacts(), pack);
		ComplianceReport report = ComplianceReport.Create("sample-run", TimeProvider.System.GetUtcNow(), pack, [deviceReport]);
		Console.WriteLine(report.ToMarkdown());

		ComplianceCounts counts = report.Counts;
		bool asExpected = first.Status == ConfigArchiveAddStatus.Added
			&& again.Status == ConfigArchiveAddStatus.Unchanged
			&& changed.Status == ConfigArchiveAddStatus.Added
			&& previous.Drifts is [{ Status: ConfigDriftStatus.Changed }]
			&& intended.Drifts is [{ Status: ConfigDriftStatus.Changed }]
			&& counts is { Failed: 3, Error: 0 };

		Console.WriteLine(asExpected ? "The drift and the three failing rules were reported." : "The result is not the expected one.");
		return asExpected;
	}

	// Git makes its object files read-only, which a recursive delete cannot remove on Windows.
	private static void Delete(DirectoryInfo directory)
	{
		foreach (FileInfo file in directory.EnumerateFiles("*", SearchOption.AllDirectories))
		{
			file.Attributes = FileAttributes.Normal;
		}

		directory.Delete(recursive: true);
	}
}
