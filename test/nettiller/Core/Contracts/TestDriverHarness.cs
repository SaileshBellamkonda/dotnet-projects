// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.TestKit.Contracts;

namespace GoldBull.NetTiller.Core.Contracts;

/// <summary>
/// The harness of a platform of the tests' own making (<c>acme_os</c>) that passes every scenario of the driver contract suite, and that a test breaks in one place with a <see langword="with"/> expression to
/// prove that the scenario of that place fails, with a message that says where.
/// </summary>
/// <remarks>
/// The platform has an alias, a login that the transport authenticates and a login dialog for each name, a detection signature, a valid platform extension, the file-transfer command set of Linux and its template platform, prompt samples and one
/// scripted device whose session costs nothing. <see cref="Descriptor"/> is what the descriptor scenarios read and <see cref="Registry"/> is what the registry scenarios read; they start as the same description,
/// and a test changes one of them to break a rule that only that side can show (a descriptor that does not validate cannot be registered at all).
/// </remarks>
internal sealed record TestDriverHarness : IDriverContractHarness
{
	/// <summary>The name of the platform.</summary>
	internal const string NAME = "acme_os";

	/// <summary>The alias of the platform.</summary>
	internal const string ALIAS = "acme";

	/// <summary>The key of the extension the platform carries.</summary>
	internal const string EXTENSION_KEY = "acme.window";

	/// <summary>Gets the description of the platform: a generic prompt, both login styles, and everything a platform may declare.</summary>
	/// <value>A descriptor that validates clean.</value>
	internal static PlatformDescriptor GoodDescriptor { get; } = (GenericPlatform.Descriptor with
	{
		Name = NAME,
		Aliases = [ALIAS],
		AcceptedLogins = [TransportLoginStyle.TransportAuthenticated, TransportLoginStyle.InBandDialog],
		TemplatePlatform = "linux",
		FileTransferPlatform = "linux",
		Detection = [new DetectionSignature { Command = "show version", Pattern = "Acme OS", Priority = 60 }],
	}).WithExtension(new TestExtension(EXTENSION_KEY));

	/// <inheritdoc/>
	public DriverContractCapabilities Capabilities { get; init; } = new() { ExtensionKeys = [EXTENSION_KEY], HasTemplates = true, HasFileTransfer = true };

	/// <inheritdoc/>
	public PlatformDescriptor Descriptor { get; init; } = GoodDescriptor;

	/// <inheritdoc/>
	public DeviceDriverRegistry Registry { get; init; } = RegistryOf(GoodDescriptor);

	/// <inheritdoc/>
	public IReadOnlyList<DriverPromptSample> PromptSamples { get; init; } =
	[
		new() { Text = "acme#", Mode = PlatformMode.User },
		new() { Text = "acme>", Mode = PlatformMode.User },
		new() { Text = "Welcome to Acme OS", IsPrompt = false },
	];

	/// <inheritdoc/>
	public IReadOnlyCollection<string>? TemplatePlatforms { get; init; } = ["linux"];

	/// <inheritdoc/>
	public IReadOnlyList<DriverSetupSample> SetupSamples { get; init; } = [Quiet(NAME)];

	/// <summary>Creates a harness whose platform declares and carries nothing a platform may leave out, and is the generic one.</summary>
	/// <returns>A harness that passes every scenario.</returns>
	internal static TestDriverHarness Bare()
	{
		PlatformDescriptor bare = GoodDescriptor with { Detection = [], Extensions = new Dictionary<string, IPlatformExtension>(), FileTransferPlatform = null, TemplatePlatform = null };
		return new TestDriverHarness
		{
			Capabilities = new DriverContractCapabilities { IsGeneric = true, HasTemplates = false, HasFileTransfer = false },
			Descriptor = bare,
			Registry = RegistryOf(bare),
		};
	}

	/// <summary>Creates the harness of a platform that accepts one login style only, so that a session protocol that logs in the other way is refused.</summary>
	/// <param name="style">The one login style the platform accepts.</param>
	/// <returns>A harness that passes every scenario; the session of its setup sample runs over the protocol that logs in the way the platform accepts.</returns>
	internal static TestDriverHarness AcceptingOnly(TransportLoginStyle style)
	{
		PlatformDescriptor only = GoodDescriptor with { AcceptedLogins = [style] };
		DriverSetupSample sample = Quiet(NAME) with { Protocol = style == TransportLoginStyle.InBandDialog ? TransportDescriptor.ForTelnetLike() : TransportDescriptor.ForSshLike() };
		return new TestDriverHarness { Descriptor = only, Registry = RegistryOf(only), SetupSamples = [sample] };
	}

	/// <summary>Creates a registry that holds the driver of a descriptor under its name and its aliases.</summary>
	/// <param name="descriptor">The descriptor the driver is built on.</param>
	/// <param name="createDriver">Creates the driver of a descriptor; <see langword="null"/> for a driver that does nothing to prepare a session.</param>
	/// <param name="configure">Changes the builder before it builds, for example to add a key; <see langword="null"/> for none.</param>
	/// <returns>The registry, with the file-transfer command set of Linux.</returns>
	internal static DeviceDriverRegistry RegistryOf(PlatformDescriptor descriptor, Func<PlatformDescriptor, DeviceDriver>? createDriver = null, Action<DeviceDriverRegistryBuilder>? configure = null)
	{
		Func<PlatformDescriptor, DeviceDriver> create = createDriver ?? (static platform => new QuietDriver(platform));
		Func<DeviceDriver> factory = () => create(descriptor);
		DeviceDriverRegistryBuilder builder = DeviceDriverRegistry.CreateEmptyBuilder();
		string[] names = [descriptor.Name, .. descriptor.Aliases];
		foreach (string name in names)
		{
			_ = builder.Add(name, factory);
		}

		Assert.True(AllDrivers.Registry.TryGetFileTransferCommandSet("linux", out FileTransferCommandSet? linux));
		_ = builder.AddFileTransferCommandSet(linux);
		configure?.Invoke(builder);
		return builder.Build();
	}

	/// <summary>Creates the scripted device of a session that costs nothing: a prompt, and a driver that waits for nothing.</summary>
	/// <param name="deviceType">The device type the session is opened with.</param>
	/// <returns>The sample, with a budget of zero for every phase.</returns>
	internal static DriverSetupSample Quiet(string deviceType) => new()
	{
		DeviceType = deviceType,
		OpenDevice = static clock => TestSessions.NewTransport(clock, "router#"),
		Command = "show version",
	};

	/// <inheritdoc/>
	public ValueTask DisposeAsync() => ValueTask.CompletedTask;

	/// <summary>An extension of the tests' own making: it holds nothing, and its check reports a violation when it is built to.</summary>
	/// <param name="Key">The key the extension reports.</param>
	/// <param name="IsValid">Whether the extension passes its own check.</param>
	internal sealed record TestExtension(string Key, bool IsValid = true) : IPlatformExtension
	{
		/// <inheritdoc/>
		public void Validate(string path, ICollection<PlatformViolation> violations)
		{
			ArgumentNullException.ThrowIfNull(path);
			ArgumentNullException.ThrowIfNull(violations);

			if (!IsValid)
			{
				violations.Add(new PlatformViolation(path + ".Value", "The value of the test extension is refused."));
			}
		}
	}

	/// <summary>A driver whose only difference from the base one is that it prepares nothing, so a session over it waits for nothing.</summary>
	/// <param name="descriptor">The descriptor.</param>
	internal class QuietDriver(PlatformDescriptor descriptor) : DeviceDriver(descriptor)
	{
		/// <inheritdoc/>
		protected internal override ValueTask PrepareAsync(DriverContext context, CancellationToken cancellationToken) => ValueTask.CompletedTask;
	}

	/// <summary>A driver that answers the template platforms of a device type with a list of the test's choosing.</summary>
	/// <param name="descriptor">The descriptor.</param>
	/// <param name="templates">The answer for a device type.</param>
	internal sealed class TemplatingDriver(PlatformDescriptor descriptor, Func<DeviceDriver, string, IReadOnlyList<string>> templates) : QuietDriver(descriptor)
	{
		/// <inheritdoc/>
		public override IReadOnlyList<string> GetTemplatePlatforms(string deviceType) => templates(this, deviceType);
	}
}
