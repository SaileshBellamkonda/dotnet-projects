// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers.Detection;

/// <summary>
/// Runs the detection of a device through the public API only: a host that adds a given set of the vendor drivers, a generic session on a scripted device, and the signature detector of the registry that the host built.
/// </summary>
/// <remarks>
/// The drivers are named as text (<c>linux</c>, <c>frr</c>, <c>vyos</c>, <c>nokia</c>, comma separated, added in the order written; empty for none of them), so that every case of a theory is a distinct row. A host that adds none of them still has the platforms that
/// the core registers by default, which is the generic platform alone: it has no signature, so the detector of such a registry has nothing to ask and writes no command.
/// </remarks>
internal static class DetectionRig
{
	private static readonly TransportDescriptor _transport = new()
	{
		Key = "ssh",
		DefaultPort = 22,
		RequiresUsername = true,
		AcceptedSecrets = TransportSecretKinds.Password,
		Login = TransportLoginStyle.TransportAuthenticated,
	};

	/// <summary>Builds a host that adds the named drivers.</summary>
	/// <param name="drivers">The names of the drivers, comma separated and in the order they are added; empty for none.</param>
	/// <param name="registry">The registry that the container of the host resolves.</param>
	/// <returns>The container of the host; the caller disposes it when it is done with the registry.</returns>
	internal static ServiceProvider HostOf(string drivers, out DeviceDriverRegistry registry)
	{
		ArgumentNullException.ThrowIfNull(drivers);

		string[] names = drivers.Length == 0 ? [] : drivers.Split(',');
		ServiceCollection services = new();
		_ = services.AddNetTiller().ConfigureDrivers(builder =>
		{
			foreach (string name in names)
			{
				Add(builder, name);
			}
		});

		ServiceProvider provider = services.BuildServiceProvider();
		registry = provider.GetRequiredService<DeviceDriverRegistry>();
		return provider;
	}

	/// <summary>Detects the platform of a device.</summary>
	/// <param name="registry">The registry of the host, which the detector reads the signatures from and the session resolves its generic platform from.</param>
	/// <param name="device">The name of the device, as <see cref="ShellDevices.Named"/> takes it.</param>
	/// <param name="hint">The device type the caller expects, or <see langword="null"/> for none.</param>
	/// <returns>The result of the detection.</returns>
	internal static async Task<DeviceTypeDetectionResult> DetectAsync(DeviceDriverRegistry registry, string device, string? hint) =>
		(await RunAsync(registry, device, hint)).Result;

	/// <summary>Detects the platform of a device and records what the detector wrote to it.</summary>
	/// <param name="registry">The registry of the host, which the detector reads the signatures from and the session resolves its generic platform from.</param>
	/// <param name="device">The name of the device, as <see cref="ShellDevices.Named"/> takes it.</param>
	/// <param name="hint">The device type the caller expects, or <see langword="null"/> for none.</param>
	/// <returns>The result of the detection and the lines written to the device while it ran.</returns>
	internal static async Task<DetectionRun> RunAsync(DeviceDriverRegistry registry, string device, string? hint)
	{
		ArgumentNullException.ThrowIfNull(registry);
		ArgumentNullException.ThrowIfNull(device);

		SteppedClock clock = new();
		DeviceConnectionOptions options = new()
		{
			Host = "device.example.com",
			Port = 22,
			DeviceType = "generic",
			Username = "netops",
			Password = "login-p4ssword",
			TimeProvider = clock,
			DriverRegistry = registry,
			Transport = _transport,
			SessionCloseTimeout = TimeSpan.FromMilliseconds(50),
		};

		await using ScriptedShell shell = new(clock, ShellDevices.Named(device));
		await using DeviceSession session = await DeviceSession.CreateAsync(shell, options, TestContext.Current.CancellationToken);
		int opened = shell.Written.Count;
		SignatureDeviceTypeDetector detector = new(registry, clock);
		DeviceTypeDetectionResult result = await detector.DetectAsync(session, hint, new DeviceTypeDetectionOptions(), TestContext.Current.CancellationToken);
		return new DetectionRun(result, [.. shell.Written.Skip(opened)]);
	}

	/// <summary>Writes the candidates of a result as text.</summary>
	/// <param name="result">The result.</param>
	/// <returns>The candidates in the order of the result, each as the device type, a colon and the accuracy, comma separated; empty for no candidate.</returns>
	internal static string Describe(DeviceTypeDetectionResult result)
	{
		ArgumentNullException.ThrowIfNull(result);

		return string.Join(',', result.Candidates.Select(static candidate => $"{candidate.DeviceType}:{candidate.Accuracy}"));
	}

	/// <summary>Checks a result against the candidates that a test expects: the whole list in order, and the best match and its accuracy, which are those of the first candidate and none for an empty list.</summary>
	/// <param name="expected">The expected candidates as <see cref="Describe"/> writes them.</param>
	/// <param name="actual">The result.</param>
	internal static void AssertCandidates(string expected, DeviceTypeDetectionResult actual)
	{
		ArgumentNullException.ThrowIfNull(expected);
		ArgumentNullException.ThrowIfNull(actual);

		Assert.Equal(expected, Describe(actual));
		if (expected.Length == 0)
		{
			Assert.Null(actual.BestMatch);
			Assert.Equal(0, actual.BestAccuracy);
			return;
		}

		string[] first = expected.Split(',')[0].Split(':');
		Assert.Equal(first[0], actual.BestMatch);
		Assert.Equal(int.Parse(first[1], CultureInfo.InvariantCulture), actual.BestAccuracy);
	}

	private static void Add(IDriversBuilder builder, string name)
	{
		_ = name switch
		{
			"linux" => builder.AddLinuxDriver(),
			"frr" => builder.AddFrrDriver(),
			"vyos" => builder.AddVyosDriver(),
			"nokia" => builder.AddNokiaDriver(),
			_ => throw new ArgumentOutOfRangeException(nameof(name), name, "No driver of this name."),
		};
	}
}
