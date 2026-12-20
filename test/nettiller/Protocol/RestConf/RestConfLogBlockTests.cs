// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.RegularExpressions;

using Microsoft.Extensions.Logging;

namespace GoldBull.NetTiller.Protocol.RestConf;

/// <summary>
/// Tests of the log-event block that the RESTCONF package reserves for itself: the block and its owner are pinned, the public check finds the block free and outside the blocks of NetTiller.Core, every log message of the assembly lies inside the block, the ids, names
/// and levels that a dashboard or an alert rule filters on are unchanged, and no template can carry a path, a query, a header, a body or a credential.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed partial class RestConfLogBlockTests
{
	private const BindingFlags LOG_METHOD_FLAGS = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance | BindingFlags.DeclaredOnly;

	/// <summary>
	/// The events of the package as they are pinned: the id, the name and the level of every log message, in order of the id. A new message is added here, never edited in place. The levels follow the SSH package: the steps of a connection and the failures that are thrown to the
	/// caller are Debug, because the caller owns reporting them; what an operator has to see (a certificate that is accepted without a check, a device that sent more than the limit, a redirect that is not followed, a device type that is unknown) is a Warning.
	/// </summary>
	private static readonly (int Id, string Name, LogLevel Level)[] _pinnedEvents =
	[
		(7200, "RestConfNoCapabilities", LogLevel.Information),
		(7201, "RestConfDeviceTypeUnknown", LogLevel.Warning),
		(7202, "RestConfUntrustedCertificateAccepted", LogLevel.Warning),
		(7203, "RestConfConnectionOpening", LogLevel.Debug),
		(7204, "RestConfConnectionOpened", LogLevel.Debug),
		(7205, "RestConfConnectFailed", LogLevel.Debug),
		(7206, "RestConfRequestFailed", LogLevel.Debug),
		(7207, "RestConfRequestRefused", LogLevel.Debug),
		(7208, "RestConfRedirectNotFollowed", LogLevel.Warning),
		(7209, "RestConfResponseLimitExceeded", LogLevel.Warning),
	];

	/// <summary>The words that name a value that must never be written to a log: the part of a request, a credential or a payload.</summary>
	private static readonly string[] _forbiddenPlaceholders =
	[
		"path", "query", "header", "body", "content", "payload", "secret", "token", "password", "credential", "authorization", "location", "url", "uri", "key", "value", "text", "message",
	];

	private static MethodInfo[] LogMethods() =>
	[
		.. typeof(RestConfLog).Assembly.GetTypes()
			.SelectMany(static type => type.GetMethods(LOG_METHOD_FLAGS))
			.Where(static method => method.GetCustomAttribute<LoggerMessageAttribute>() is not null),
	];

	[GeneratedRegex(@"\{(?<name>[A-Za-z0-9_@]+)\}")]
	private static partial Regex Placeholder();

	/// <summary>
	/// Verifies that the block of the package is the one that was set aside for it: from 7200 to 7299, inside the ids that are reserved for packages.
	/// </summary>
	[Fact]
	public void Block_OfThePackage_IsPinned()
	{
		// Act and Assert
		Assert.Equal((7200, 7299), (RestConfLog.Block.First, RestConfLog.Block.Last));
	}

	/// <summary>
	/// Verifies that the owner of the block is the full name of the assembly of the package, as the owner of every verb of the package is.
	/// </summary>
	[Fact]
	public void Owner_OfTheBlock_IsTheNameOfTheAssembly()
	{
		// Act and Assert
		Assert.Equal("GoldBull.NetTiller.Protocol.RestConf", RestConfLog.OWNER);
		Assert.Equal(RestConfLog.OWNER, typeof(RestConfLog).Assembly.GetName().Name);
	}

	/// <summary>
	/// Verifies that the block is free: the public check accepts it under the owner of the package, and it shares no id with a block of NetTiller.Core.
	/// </summary>
	[Fact]
	public void Block_OfThePackage_IsAccepted_AndOutsideEveryCoreBlock()
	{
		// Act
		IReadOnlyList<string> violations = LogEventBlocks.Check(RestConfLog.OWNER, RestConfLog.Block);

		// Assert
		Assert.Empty(violations);
	}

	/// <summary>
	/// Verifies that every id of every log message of the assembly is explicit, unique and inside the block of the package.
	/// </summary>
	[Fact]
	public void Ids_OfEveryLogMessageOfTheAssembly_LieInsideTheBlock()
	{
		// Arrange
		Type[] logTypes = [.. LogMethods().Select(static method => method.DeclaringType!).Distinct()];

		// Act
		IReadOnlyList<string> violations = LogEventRangeValidator.ValidateEventIds(logTypes, [RestConfLog.Block]);

		// Assert
		Assert.Empty(violations);
	}

	/// <summary>
	/// Verifies that the log messages of the assembly are exactly the pinned events, with the ids, names and levels that a dashboard or an alert rule filters on.
	/// </summary>
	[Fact]
	public void LogMessages_AreExactlyThePinnedEvents()
	{
		// Act
		(int Id, string Name, LogLevel Level)[] actual =
		[
			.. LogMethods().Select(static method => method.GetCustomAttribute<LoggerMessageAttribute>()!)
				.Select(static attribute => (attribute.EventId, attribute.EventName ?? string.Empty, attribute.Level))
				.OrderBy(static triple => triple.EventId),
		];

		// Assert
		Assert.Equal(_pinnedEvents, actual);
	}

	/// <summary>
	/// Verifies that every message of the package lives in the one log class, so that the block is read in one place.
	/// </summary>
	[Fact]
	public void EveryLogMessage_IsDeclaredInTheLogClass()
	{
		// Act
		Type[] declaring = [.. LogMethods().Select(static method => method.DeclaringType!).Distinct()];

		// Assert
		Assert.Equal([typeof(RestConfLog)], declaring);
	}

	/// <summary>
	/// Verifies that no template names a value that could hold a path, a query, a header, a body or a credential: a request carries those, and a log line must not repeat them. The arguments that remain are an endpoint, a method, a status, an enumeration or a type name.
	/// </summary>
	[Fact]
	public void Templates_NameNoPathQueryHeaderBodyOrSecret()
	{
		// Act
		string[] offending =
		[
			.. LogMethods().Select(static method => method.GetCustomAttribute<LoggerMessageAttribute>()!).SelectMany(static attribute =>
				Placeholder().Matches(attribute.Message ?? string.Empty)
					.Select(static match => match.Groups["name"].Value)
					.Where(static name => _forbiddenPlaceholders.Any(word => name.Contains(word, StringComparison.OrdinalIgnoreCase)))
					.Select(name => $"{attribute.EventName}: {{{name}}}")),
		];

		// Assert
		Assert.Empty(offending);
	}
}
