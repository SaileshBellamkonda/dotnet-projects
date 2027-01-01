// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Core.Contracts;

using Microsoft.Extensions.Logging;

namespace GoldBull.NetTiller.Core.Telemetry;

/// <summary>
/// The hygiene of the log messages of <c>NetTiller.Core</c>, read from the attributes of the compiled assembly: every message has an explicit, unique event id inside a block of this assembly, a fixed template whose
/// placeholders match the parameters, and no parameter that could carry a secret, device text, a command, or an exception.
/// </summary>
/// <remarks>
/// These tests judge every <c>[LoggerMessage]</c> method of the assembly, including the ones added later: a message that breaks a rule fails here, which is the merge gate for the logs of the library.
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed partial class NetTillerLogHygieneTests
{
	/// <summary>The bounded string parameters that may appear at Information or above (everything else must be an enumeration, a number, a boolean, or a GUID).</summary>
	private static readonly HashSet<string> _boundedStringParameters = new(StringComparer.Ordinal)
	{
		"deviceType", "outcome", "operation", "exceptionType", "protocol", "cause",
	};

	/// <summary>The string parameters of one method that are bounded although their name is not on the list of bounded string parameters, each with the reason: the name is too general to be allowed for every message.</summary>
	private static readonly Dictionary<string, string[]> _boundedStringExemptions = new(StringComparer.Ordinal)
	{
		// The component of a governance call that did not answer in time is one of two constants of the library (the gate or the guard) and never text of a caller.
		["CallTimedOut"] = ["component"],
	};

	/// <summary>The parameters of one method that are allowed although their name is on the list of names that are forbidden at Information or above, each with the reason.</summary>
	private static readonly Dictionary<string, string[]> _endpointExemptions = new(StringComparer.Ordinal)
	{
		// The Warning of an abandoned close names the endpoint: it is configuration, not device text, and an operator has no other way to find the device whose close hung.
		["SessionCloseAbandoned"] = ["host", "port"],

		// The Warning about a host that is leased under two identities names the host, for the same reason: it is the configuration that needs a device key.
		["DeviceUnderTwoIdentities"] = ["host"],
	};

	private static readonly Regex _placeholder = PlaceholderPattern();

	private static readonly Regex _pascalCase = PascalCasePattern();

	private static readonly Regex _forbiddenAtInformation = ForbiddenAtInformationPattern();

	private static readonly Regex _secretLike = SecretLikePattern();

	[GeneratedRegex(@"\{([^{}]*)\}", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
	private static partial Regex PlaceholderPattern();

	[GeneratedRegex(@"^[A-Z][A-Za-z0-9]*$", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
	private static partial Regex PascalCasePattern();

	[GeneratedRegex(@"secret|password|passphrase|credential|token|key|command|output|banner|prompt|config|text|line|response|message|reason|detail|host|address|user|payload|data", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
	private static partial Regex ForbiddenAtInformationPattern();

	[GeneratedRegex(@"secret|password|passphrase|credential|token|private|passwd", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
	private static partial Regex SecretLikePattern();

	/// <summary>The owners that the tests of the reservations use; they are plain names, as the owner constant of a package is.</summary>
	private const string OWNER_ONE = "Hygiene.Package.One";

	private const string OWNER_TWO = "Hygiene.Package.Two";

	private const string OWNER_THREE = "Hygiene.Package.Three";

	private const string OWNER_PLUGINS = "Hygiene.Package.Plugins";

	private const string CONTENDER_PREFIX = "Hygiene.Contender.";

	/// <summary>The first id of the region of the packages: no block of the registry reaches it.</summary>
	private const int PACKAGE_REGION_FIRST = 14000;

	/// <summary>The number of threads that reserve at the same moment.</summary>
	private const int CONTENDERS = 8;

	/// <summary>The number of rounds of each test of the threads: a round is a fresh set of threads that start together, and a race between the read of the reservations and the write of one shows in some rounds and not in every one.</summary>
	private const int ROUNDS = 200;

	/// <summary>The first id of the windows of the rounds in which the threads ask for overlapping blocks: every round takes two ids, and no other test reserves an id from here to the first id of the next window.</summary>
	private const int OVERLAPPING_ROUNDS_FIRST = 19100;

	/// <summary>The first id of the windows of the rounds in which the threads ask for the same block: every round takes one id, and the window follows the last window of the overlapping rounds.</summary>
	private const int SAME_BLOCK_ROUNDS_FIRST = 19500;

	/// <summary>The time that a thread waits for the others, and that the test waits for the threads; neither is reached unless a thread is stuck.</summary>
	private static readonly TimeSpan _contentionTimeout = TimeSpan.FromSeconds(60);

	/// <summary>The blocks of the registry as they are pinned: the first id, the last id and the owner. A change to a block of this assembly, or to the set of blocks, fails the test that reads the table, and is made here on purpose.</summary>
	private static readonly (int First, int Last, LogEventOwner Owner)[] _pinnedRanges =
	[
		(1000, 1099, LogEventOwner.Core),
		(1100, 1199, LogEventOwner.Plugin),
		(1200, 1299, LogEventOwner.Plugin),
		(1300, 1999, LogEventOwner.Plugin),
		(2000, 2999, LogEventOwner.Core),
		(3000, 3999, LogEventOwner.Core),
		(4000, 4999, LogEventOwner.Core),
		(5000, 5999, LogEventOwner.Core),
		(6000, 6999, LogEventOwner.Core),
		(7000, 7999, LogEventOwner.Plugin),
		(8000, 8999, LogEventOwner.Core),
		(9000, 9099, LogEventOwner.Core),
		(9100, 9199, LogEventOwner.Core),
		(9200, 9299, LogEventOwner.Core),
		(10000, 10999, LogEventOwner.Core),
		(11000, 11999, LogEventOwner.Core),
		(12000, 12999, LogEventOwner.Plugin),
		(13000, 13999, LogEventOwner.Plugin),
	];

	/// <summary>The event ids that exist, by the nested class of the registry and the name of the constant. A dashboard or an alert rule filters on them, so none changes; a new id is added to the table, never edited in it.</summary>
	private static readonly Dictionary<string, int> _pinnedEventIds = new(StringComparer.Ordinal)
	{
		["Connection.SESSION_CLOSE_ABANDONED"] = 1000,
		["Connection.PROBE_COMPLETED"] = 1001,
		["Pool.SESSION_EVICTED"] = 6000,
		["Pool.SESSION_DISCARDED"] = 6001,
		["Pool.SWEEP_FAILED"] = 6002,
		["Lease.LEASE_LOST"] = 6100,
		["Lease.LEASE_STORE_UNAVAILABLE"] = 6101,
		["Lease.LEASE_RENEWAL_FAILED"] = 6102,
		["Lease.LEASE_RELEASE_FAILED"] = 6103,
		["Lease.ENDPOINT_CHANNEL_UNAVAILABLE"] = 6104,
		["Lease.DEVICE_UNDER_TWO_IDENTITIES"] = 6105,
		["Features.CAPABILITY_PROVIDER_FAILED"] = 10000,
		["Features.FACILITY_DISPOSE_FAILED"] = 10001,
		["Features.FEATURES_IN_FORCE"] = 10002,
		["Session.SESSION_PREPARED"] = 2000,
		["Session.SESSION_POISONED"] = 2001,
		["Session.CLEANUP_SKIPPED"] = 2002,
		["Session.CLEANUP_FAILED"] = 2003,
		["Session.TRANSPORT_CLOSE_FAILED"] = 2004,
		["Session.IGNORED_FAILURE"] = 2005,
		["Session.OPERATION_IGNORED_CLOSE"] = 2006,
		["Configuration.CONFIG_ERROR_DETECTED"] = 3000,
		["Configuration.CANDIDATE_NOT_CLEAN"] = 3001,
		["Configuration.CANDIDATE_DISCARDED"] = 3002,
		["Configuration.CANDIDATE_DISCARD_FAILED"] = 3003,
		["Operation.STARTED"] = 9000,
		["Operation.COMPLETED"] = 9001,
		["Operation.FAILED"] = 9002,
		["Operation.STREAM_EVENTS_DROPPED"] = 9003,
		["Transcript.UNAVAILABLE"] = 9100,
		["Transcript.LIMIT_REACHED"] = 9101,
		["Transcript.FILE_CREATED"] = 9102,
		["Governance.AUDIT_SINK_FAILED"] = 11000,
		["Governance.CONNECTION_GUARD_OBSERVE_FAILED"] = 11010,
		["Governance.CALL_TIMED_OUT"] = 11020,
		["Governance.PAYLOAD_WITHHELD"] = 11030,
	};

	/// <summary>One <c>[LoggerMessage]</c> method with the values of its attribute.</summary>
	private sealed record LogMessage(string Type, string Method, int EventId, string? EventName, LogLevel Level, string? Message, ParameterInfo[] Parameters, MethodInfo Info)
	{
		public string Name => $"{Type}.{Method}";

		/// <summary>The parameters the template can reference: everything but the logger.</summary>
		public IEnumerable<ParameterInfo> TemplateParameters => Parameters.Where(static parameter => parameter.ParameterType != typeof(ILogger));
	}

	private static List<LogMessage> Messages() =>
	[
		.. typeof(NetTillerLog).Assembly.GetTypes()
			.SelectMany(static type => type.GetMethods(BindingFlags.Static | BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
			.Select(static method => (Method: method, Attribute: method.GetCustomAttribute<LoggerMessageAttribute>()))
			.Where(static pair => pair.Attribute is not null)
			.Select(static pair => new LogMessage(
				pair.Method.DeclaringType!.Name,
				pair.Method.Name,
				pair.Attribute!.EventId,
				pair.Attribute.EventName,
				pair.Attribute.Level,
				pair.Attribute.Message,
				pair.Method.GetParameters(),
				pair.Method))
			.OrderBy(static message => message.EventId),
	];

	private static string ParametersOf(LogMessage message) => string.Join(", ", message.Parameters.Select(static parameter => $"{parameter.ParameterType.Name} {parameter.Name}"));

	/// <summary>
	/// Verifies that the scan sees the messages of the assembly (a hygiene test that finds nothing proves nothing).
	/// </summary>
	[Fact]
	public void Scan_FindsTheMessagesOfTheAssembly()
	{
		// Arrange and Act
		List<LogMessage> messages = Messages();

		// Assert
		Assert.True(messages.Count >= 5, $"only {messages.Count} messages were found.");
		Assert.Contains(messages, static message => message.Method == "SessionCloseAbandoned");
		Assert.Contains(messages, static message => message.Method == "OperationFailed");
	}

	/// <summary>
	/// Verifies that every message sets its event id explicitly (the generator would hash the method name otherwise), that the ids are unique, and that each lies in a block that belongs to this assembly.
	/// </summary>
	[Fact]
	public void EventIds_AreExplicit_Unique_AndInsideABlockOfThisAssembly()
	{
		// Arrange
		List<NetTillerLogEventRange> own = [.. NetTillerLogEvents.Ranges.Where(static range => range.Owner == LogEventOwner.Core)];
		List<Type> logTypes = [.. Messages().Select(static message => message.Info.DeclaringType!).Distinct()];

		// Act
		IReadOnlyList<string> violations = LogEventRangeValidator.ValidateEventIds(logTypes, own);

		// Assert
		Assert.Empty(violations);
	}

	/// <summary>
	/// Verifies that every message has a unique event name in PascalCase, so a filter can use either the id or the name.
	/// </summary>
	[Fact]
	public void EventNames_AreSet_Unique_AndPascalCase()
	{
		// Arrange
		List<LogMessage> messages = Messages();

		// Act and Assert
		Assert.All(messages, message => Assert.False(string.IsNullOrWhiteSpace(message.EventName), $"{message.Name} has no event name."));
		Assert.All(messages, message => Assert.Matches(_pascalCase, message.EventName!));
		foreach (IGrouping<string?, LogMessage> duplicate in messages.GroupBy(static message => message.EventName, StringComparer.Ordinal).Where(static group => group.Count() > 1))
		{
			Assert.Fail($"Event name {duplicate.Key} is used by {string.Join(", ", duplicate.Select(static message => message.Name))}.");
		}
	}

	/// <summary>
	/// Verifies that every template is fixed text with simple, PascalCase placeholders, that each placeholder names a parameter, and that every parameter is used.
	/// </summary>
	[Fact]
	public void Templates_AreFixedText_WithPlaceholdersThatMatchTheParameters()
	{
		// Arrange
		List<LogMessage> messages = Messages();

		// Act and Assert
		foreach (LogMessage message in messages)
		{
			Assert.False(string.IsNullOrWhiteSpace(message.Message), $"{message.Name} has no template.");
			Assert.True(message.Message.Length <= 600, $"{message.Name}: the template is {message.Message.Length} characters.");
			Assert.DoesNotContain('\n', message.Message);
			Assert.DoesNotContain('\r', message.Message);
			Assert.DoesNotContain("{{", message.Message, StringComparison.Ordinal);

			List<string> placeholders = [.. _placeholder.Matches(message.Message).Select(static match => match.Groups[1].Value)];
			Assert.All(placeholders, name => Assert.True(_pascalCase.IsMatch(name), $"{message.Name}: the placeholder '{{{name}}}' is not a plain PascalCase name (no format strings, no indexes)."));

			HashSet<string> parameterNames = new(message.TemplateParameters.Select(static parameter => parameter.Name!), StringComparer.OrdinalIgnoreCase);
			Assert.All(placeholders, name => Assert.True(parameterNames.Contains(name), $"{message.Name}: the placeholder '{{{name}}}' has no parameter."));
			HashSet<string> used = new(placeholders, StringComparer.OrdinalIgnoreCase);
			Assert.All(parameterNames, name => Assert.True(used.Contains(name), $"{message.Name}: the parameter '{name}' is not used by the template."));
			Assert.Equal(placeholders.Count, placeholders.Distinct(StringComparer.Ordinal).Count());
		}
	}

	/// <summary>
	/// Verifies the shape of every message method: internal, static, <see langword="void"/>, with the logger as the first parameter.
	/// </summary>
	[Fact]
	public void Methods_AreInternalStaticVoid_WithTheLoggerFirst()
	{
		// Arrange
		List<LogMessage> messages = Messages();

		// Act and Assert
		Assert.All(messages, message =>
		{
			Assert.True(message.Info.IsStatic, $"{message.Name} is not static.");
			Assert.Equal(typeof(void), message.Info.ReturnType);
			Assert.True(message.Info.IsAssembly, $"{message.Name} is not internal.");
			Assert.True(message.Parameters.Length > 0 && message.Parameters[0].ParameterType == typeof(ILogger), $"{message.Name}: the first parameter is not the logger.");
			Assert.Equal(1, message.Parameters.Count(static parameter => parameter.ParameterType == typeof(ILogger)));
		});
	}

	/// <summary>
	/// Verifies that no message takes an exception: an exception is described with the fields of a <see cref="DeviceFailureDiagnostic"/>, so its text cannot reach a logger through a message.
	/// </summary>
	[Fact]
	public void NoMessage_TakesAnException()
	{
		// Arrange
		List<LogMessage> messages = Messages();

		// Act and Assert
		Assert.All(messages, message => Assert.DoesNotContain(message.Parameters, static parameter => typeof(Exception).IsAssignableFrom(parameter.ParameterType)));
	}

	/// <summary>
	/// Verifies that at Information or above a parameter is an enumeration, a number, a boolean, a GUID or a bounded string, and that no parameter is named like a secret, a command, device text, a host or an exception message.
	/// </summary>
	[Fact]
	public void AtInformationOrAbove_ParametersAreBounded_AndNeverNamedLikeDeviceTextOrSecrets()
	{
		// Arrange
		List<LogMessage> messages = [.. Messages().Where(static message => message.Level >= LogLevel.Information)];

		// Act and Assert
		Assert.NotEmpty(messages);
		foreach (LogMessage message in messages)
		{
			string[] exempt = _endpointExemptions.TryGetValue(message.Method, out string[]? names) ? names : [];
			string[] boundedStrings = _boundedStringExemptions.TryGetValue(message.Method, out string[]? strings) ? strings : [];
			foreach (ParameterInfo parameter in message.TemplateParameters)
			{
				string name = parameter.Name!;
				if (exempt.Contains(name, StringComparer.Ordinal))
				{
					continue;
				}

				Assert.False(_forbiddenAtInformation.IsMatch(name), $"{message.Name} ({message.Level}): the parameter '{name}' is named like text a device or a secret could supply.");
				bool bounded = parameter.ParameterType != typeof(string) || _boundedStringParameters.Contains(name) || boundedStrings.Contains(name, StringComparer.Ordinal);
				Assert.True(bounded, $"{message.Name} ({message.Level}): the string parameter '{name}' is not one of the bounded ones ({string.Join(", ", _boundedStringParameters.Order(StringComparer.Ordinal))}). Parameters: {ParametersOf(message)}.");
			}
		}
	}

	/// <summary>
	/// Verifies that at no level does a parameter carry a name that suggests a secret.
	/// </summary>
	[Fact]
	public void AtAnyLevel_NoParameterIsNamedLikeASecret()
	{
		// Arrange
		List<LogMessage> messages = Messages();

		// Act and Assert
		Assert.All(messages, message => Assert.All(message.TemplateParameters, parameter =>
			Assert.False(_secretLike.IsMatch(parameter.Name!), $"{message.Name}: the parameter '{parameter.Name}' is named like a secret.")));
	}

	/// <summary>
	/// Verifies that the endpoint exemption is the narrow one it was meant to be: two methods, both at Warning, and nothing else names a host above Debug.
	/// </summary>
	[Fact]
	public void TheEndpointExemption_CoversOnlyTheTwoWarningsThatNameAHost()
	{
		// Arrange
		List<LogMessage> aboveDebug = [.. Messages().Where(static message => message.Level > LogLevel.Debug)];

		// Act
		List<string> namingAHost = [.. aboveDebug.Where(static message => message.TemplateParameters.Any(static parameter => string.Equals(parameter.Name, "host", StringComparison.Ordinal))).Select(static message => message.Method)];

		// Assert
		Assert.Equal(["DeviceUnderTwoIdentities", "SessionCloseAbandoned"], namingAHost.Order(StringComparer.Ordinal));
		Assert.All(aboveDebug.Where(message => namingAHost.Contains(message.Method)), static message => Assert.Equal(LogLevel.Warning, message.Level));
		Assert.Equal(_endpointExemptions.Keys.Order(StringComparer.Ordinal), namingAHost.Order(StringComparer.Ordinal));
	}

	/// <summary>
	/// Verifies that the messages of the operation lifecycle are all Debug: a failure is thrown to the caller, which owns reporting it, so reporting it again above Debug would report every failure twice.
	/// </summary>
	[Fact]
	public void OperationLifecycleMessages_AreDebug()
	{
		// Arrange
		List<LogMessage> lifecycle = [.. Messages().Where(static message => message.EventId is >= 9000 and <= 9099)];

		// Act and Assert
		Assert.Equal(4, lifecycle.Count);
		Assert.All(lifecycle, static message => Assert.Equal(LogLevel.Debug, message.Level));
	}

	/// <summary>
	/// Verifies, over the sources, that nothing in <c>NetTiller.Core</c> logs through the extension methods of <see cref="ILogger"/> (<c>LogDebug</c>, <c>LogError</c>, <c>logger.Log(...)</c>) or <c>LoggerMessage.Define</c>:
	/// every message is a source-generated method that the tests above judge.
	/// </summary>
	[Fact]
	public void Sources_LogOnlyThroughGeneratedMessages()
	{
		// Arrange
		string root = ContractSources.ProductDirectory;
		string[] skipped = ["Protocol", "Templates", "obj", "bin"];
		Regex direct = DirectLoggingPattern();

		// Act
		List<string> offenders =
		[
			.. Directory.EnumerateFiles(root, "*.cs", SearchOption.AllDirectories)
				.Where(path => !Path.GetRelativePath(root, path).Split(Path.DirectorySeparatorChar).Any(segment => skipped.Contains(segment, StringComparer.Ordinal)))
				.Where(path => direct.IsMatch(File.ReadAllText(path)))
				.Select(path => Path.GetRelativePath(root, path)),
		];

		// Assert
		Assert.Empty(offenders);
	}

	[GeneratedRegex(@"\b\w*[lL]ogger\w*\??\s*\.\s*Log(Trace|Debug|Information|Warning|Error|Critical)?\s*[(<]|\bLoggerMessage\s*\.\s*Define\b", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 2000)]
	private static partial Regex DirectLoggingPattern();
}
