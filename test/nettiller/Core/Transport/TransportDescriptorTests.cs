// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Transport;

/// <summary>
/// Tests of <see cref="TransportDescriptor"/>: the defaults of the members that have one, the validation of the members that take a value (the key of the protocol, the default port, the login style and the telemetry name) (also through a <see langword="with"/> expression), and the value equality.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class TransportDescriptorTests
{
	private static TransportDescriptor Plain(string name = "acme-link") => new()
	{
		Key = name,
		RequiresUsername = false,
		AcceptedSecrets = TransportSecretKinds.None,
		Login = TransportLoginStyle.TransportAuthenticated,
	};

	/// <summary>
	/// Verifies that a descriptor that sets only the required members has no default port, supports the file channel and the connection without a shell, is reported as <c>other</c> and does not skip the preflight.
	/// </summary>
	[Fact]
	public void New_WithTheRequiredMembersOnly_HasTheDocumentedDefaults()
	{
		// Arrange
		// Act
		TransportDescriptor descriptor = Plain();

		// Assert
		Assert.Equal("acme-link", descriptor.Key);
		Assert.Null(descriptor.DefaultPort);
		Assert.True(descriptor.SupportsFileChannel);
		Assert.True(descriptor.SupportsShelllessConnection);
		Assert.Equal("other", descriptor.TelemetryName);
		Assert.False(descriptor.SkipsConfigPreflight);
	}

	/// <summary>
	/// Verifies that a key of the grammar of a protocol key is stored as it is, in a <see langword="with"/> expression and in an initializer, and that the copy leaves the original at its key: the ends of the length (1 and 32 characters),
	/// the characters that the grammar allows, and the two keys the first-party packages own.
	/// </summary>
	/// <param name="key">A value of the grammar.</param>
	[Theory]
	[InlineData("ssh")]
	[InlineData("telnet")]
	[InlineData("a")]
	[InlineData("x9-y")]
	[InlineData("abcdefghijklmnopqrstuvwxyz012345")]
	public void Key_WithAKeyOfTheGrammar_IsStored(string key)
	{
		// Arrange
		TransportDescriptor plain = Plain();

		// Act
		TransportDescriptor copy = plain with { Key = key };
		TransportDescriptor created = Plain(key);

		// Assert
		Assert.Equal(key, copy.Key);
		Assert.Equal(key, created.Key);
		Assert.Equal("acme-link", plain.Key);
	}

	/// <summary>
	/// Verifies that a key outside the grammar of a protocol key is refused when it is set, in a <see langword="with"/> expression and in an initializer, with fixed text that does not repeat the value: an empty string, 33 characters,
	/// capital letters (first or later), an underscore, a first character that is no letter, characters that are no lower-case ASCII letters, digits or hyphens, and a trailing line break.
	/// </summary>
	/// <param name="key">A value outside the grammar.</param>
	[Theory]
	[InlineData("")]
	[InlineData("abcdefghijklmnopqrstuvwxyz0123456")]
	[InlineData("SSH")]
	[InlineData("Acme-link")]
	[InlineData("acme-Link")]
	[InlineData("acme_link")]
	[InlineData("9acme")]
	[InlineData("-acme")]
	[InlineData("acme link")]
	[InlineData("acme.link")]
	[InlineData("acm\u00e9")]
	[InlineData("acme\n")]
	public void Key_OutsideTheGrammar_IsRefusedWithoutTheValue(string key)
	{
		// Arrange
		const string expectedMessage = "A transport name is 1 to 32 lower-case ASCII letters, digits or hyphens, starting with a letter; an underscore is not allowed. (Parameter 'value')";
		TransportDescriptor plain = Plain();

		// Act
		ArgumentException copyFailure = Assert.Throws<ArgumentException>(() => plain with { Key = key });
		ArgumentException createdFailure = Assert.Throws<ArgumentException>(() => Plain(key));

		// Assert
		Assert.Equal("value", copyFailure.ParamName);
		Assert.Equal(expectedMessage, copyFailure.Message);
		Assert.Equal("value", createdFailure.ParamName);
		Assert.Equal(expectedMessage, createdFailure.Message);
		Assert.Equal("acme-link", plain.Key);
	}

	/// <summary>
	/// Verifies that a missing key is refused with an <see cref="ArgumentNullException"/> that names the value, in a <see langword="with"/> expression and in an initializer.
	/// </summary>
	[Fact]
	public void Key_WhenNull_IsRefusedWithArgumentNull()
	{
		// Arrange
		TransportDescriptor plain = Plain();

		// Act
		ArgumentNullException copyFailure = Assert.Throws<ArgumentNullException>(() => plain with { Key = null! });
		ArgumentNullException createdFailure = Assert.Throws<ArgumentNullException>(() => Plain(null!));

		// Assert
		Assert.Equal("value", copyFailure.ParamName);
		Assert.Equal("value", createdFailure.ParamName);
	}

	/// <summary>
	/// Verifies that the ends of the range of a default port are accepted, in the initializer and in a <see langword="with"/> expression.
	/// </summary>
	/// <param name="port">A valid port.</param>
	[Theory]
	[InlineData(1)]
	[InlineData(22)]
	[InlineData(65535)]
	public void DefaultPort_WithAValidPort_IsStored(int port)
	{
		// Arrange
		TransportDescriptor plain = Plain();

		// Act
		TransportDescriptor copy = plain with { DefaultPort = port };

		// Assert
		Assert.Equal(port, copy.DefaultPort);
		Assert.Null(plain.DefaultPort);
	}

	/// <summary>
	/// Verifies that a port outside 1 to 65535 is refused when it is set, in a <see langword="with"/> expression too.
	/// </summary>
	/// <param name="port">An invalid port.</param>
	[Theory]
	[InlineData(0)]
	[InlineData(-1)]
	[InlineData(65536)]
	public void DefaultPort_OutsideTheRange_IsRefused(int port)
	{
		// Arrange
		TransportDescriptor plain = Plain();

		// Act and Assert
		_ = Assert.Throws<ArgumentOutOfRangeException>(() => plain with { DefaultPort = port });
		_ = Assert.Throws<ArgumentOutOfRangeException>(() => new TransportDescriptor
		{
			Key = TestProtocols.SSH,
			RequiresUsername = true,
			AcceptedSecrets = TransportSecretKinds.Password,
			Login = TransportLoginStyle.TransportAuthenticated,
			DefaultPort = port,
		});
	}

	/// <summary>
	/// Verifies that both defined login styles are accepted, in the initializer and in a <see langword="with"/> expression.
	/// </summary>
	/// <param name="style">A defined login style.</param>
	[Theory]
	[InlineData(TransportLoginStyle.TransportAuthenticated)]
	[InlineData(TransportLoginStyle.InBandDialog)]
	public void Login_WithADefinedStyle_IsStored(TransportLoginStyle style)
	{
		// Arrange
		TransportDescriptor plain = Plain();

		// Act
		TransportDescriptor copy = plain with { Login = style };
		TransportDescriptor created = new()
		{
			Key = TestProtocols.SSH,
			RequiresUsername = true,
			AcceptedSecrets = TransportSecretKinds.Password,
			Login = style,
		};

		// Assert
		Assert.Equal(style, copy.Login);
		Assert.Equal(style, created.Login);
	}

	/// <summary>
	/// Verifies that the zero value (the "not set" sentinel) and any number that is no member of the enumeration are refused when the login style is set, with fixed text that does not repeat the value, in a <see langword="with"/> expression too.
	/// </summary>
	/// <param name="style">The zero value, or a number outside the enumeration.</param>
	[Theory]
	[InlineData(default(TransportLoginStyle))]
	[InlineData((TransportLoginStyle)3)]
	[InlineData((TransportLoginStyle)99)]
	[InlineData((TransportLoginStyle)(-1))]
	public void Login_WithAValueOutsideTheEnum_IsRefused(TransportLoginStyle style)
	{
		// Arrange
		const string expectedMessage = "A login style must be TransportAuthenticated or InBandDialog. (Parameter 'value')";
		TransportDescriptor plain = Plain();

		// Act
		ArgumentOutOfRangeException copyFailure = Assert.Throws<ArgumentOutOfRangeException>(() => plain with { Login = style });
		ArgumentOutOfRangeException createdFailure = Assert.Throws<ArgumentOutOfRangeException>(() => new TransportDescriptor
		{
			Key = TestProtocols.SSH,
			RequiresUsername = true,
			AcceptedSecrets = TransportSecretKinds.Password,
			Login = style,
		});

		// Assert
		Assert.Equal("value", copyFailure.ParamName);
		Assert.Equal(expectedMessage, copyFailure.Message);
		Assert.Equal("value", createdFailure.ParamName);
		Assert.Equal(expectedMessage, createdFailure.Message);
	}

	/// <summary>
	/// Verifies the number of each login style: the numbers are part of the contract of the enumeration, so a change of one is a breaking change that has to be deliberate.
	/// </summary>
	/// <param name="style">A member of the enumeration.</param>
	/// <param name="number">The number that the member has had since the sentinel was added.</param>
	[Theory]
	[InlineData(TransportLoginStyle.Unspecified, 0)]
	[InlineData(TransportLoginStyle.TransportAuthenticated, 1)]
	[InlineData(TransportLoginStyle.InBandDialog, 2)]
	public void TransportLoginStyle_Member_HasTheDocumentedNumber(TransportLoginStyle style, int number)
	{
		// Arrange
		// Act
		int actual = (int)style;

		// Assert
		Assert.Equal(number, actual);
	}

	/// <summary>
	/// Verifies that a telemetry name of the grammar of a protocol key is stored as it is, in a <see langword="with"/> expression and in an initializer, and that the copy leaves the original at its default: the ends of the length (1 and 32 characters),
	/// the characters that the grammar allows, a name that no package of the library owns, and the three values the library has always reported.
	/// </summary>
	/// <param name="name">A value of the grammar.</param>
	[Theory]
	[InlineData("ssh")]
	[InlineData("telnet")]
	[InlineData("other")]
	[InlineData("acme-link")]
	[InlineData("a")]
	[InlineData("x9-y")]
	[InlineData("abcdefghijklmnopqrstuvwxyz012345")]
	public void TelemetryName_WithAKeyOfTheGrammar_IsStored(string name)
	{
		// Arrange
		TransportDescriptor plain = Plain();

		// Act
		TransportDescriptor copy = plain with { TelemetryName = name };
		TransportDescriptor created = new()
		{
			Key = plain.Key,
			RequiresUsername = false,
			AcceptedSecrets = TransportSecretKinds.None,
			Login = TransportLoginStyle.TransportAuthenticated,
			TelemetryName = name,
		};

		// Assert
		Assert.Equal(name, copy.TelemetryName);
		Assert.Equal(name, created.TelemetryName);
		Assert.Equal("other", plain.TelemetryName);
	}

	/// <summary>
	/// Verifies that a telemetry name outside the grammar of a protocol key is refused when it is set, in a <see langword="with"/> expression and in an initializer, with fixed text that names no protocol and does not repeat the value, because an
	/// unbounded tag value would be an unbounded series: 33 characters, capital letters (first or later), an underscore, a first character that is no letter, characters that are no lower-case ASCII letters, digits or hyphens, and a trailing line break.
	/// </summary>
	/// <param name="name">A value outside the grammar.</param>
	[Theory]
	[InlineData("abcdefghijklmnopqrstuvwxyz0123456")]
	[InlineData("SSH")]
	[InlineData("Acme-link")]
	[InlineData("acme-Link")]
	[InlineData("acme_link")]
	[InlineData("9acme")]
	[InlineData("-acme")]
	[InlineData("acme link")]
	[InlineData("acme.link")]
	[InlineData(" acme")]
	[InlineData("acm\u00e9")]
	[InlineData("acme\n")]
	public void TelemetryName_OutsideTheGrammar_IsRefusedWithoutTheValue(string name)
	{
		// Arrange
		const string expectedMessage = "A telemetry name is 1 to 32 lower-case ASCII letters, digits or hyphens, starting with a letter; an underscore is not allowed. (Parameter 'value')";
		TransportDescriptor plain = Plain();

		// Act
		ArgumentException copyFailure = Assert.Throws<ArgumentException>(() => plain with { TelemetryName = name });
		ArgumentException createdFailure = Assert.Throws<ArgumentException>(() => new TransportDescriptor
		{
			Key = plain.Key,
			RequiresUsername = false,
			AcceptedSecrets = TransportSecretKinds.None,
			Login = TransportLoginStyle.TransportAuthenticated,
			TelemetryName = name,
		});

		// Assert
		Assert.Equal("value", copyFailure.ParamName);
		Assert.Equal(expectedMessage, copyFailure.Message);
		Assert.Equal("value", createdFailure.ParamName);
		Assert.Equal(expectedMessage, createdFailure.Message);
	}

	/// <summary>
	/// Verifies that an empty telemetry name and a missing one are refused.
	/// </summary>
	[Fact]
	public void TelemetryName_WhenEmptyOrNull_IsRefused()
	{
		// Arrange
		TransportDescriptor plain = Plain();

		// Act and Assert
		_ = Assert.Throws<ArgumentException>(() => plain with { TelemetryName = string.Empty });
		_ = Assert.Throws<ArgumentNullException>(() => plain with { TelemetryName = null! });
	}

	/// <summary>
	/// Verifies that two descriptors with the same members are equal and have the same hash code, and that each member counts: a copy that differs in one member is not equal.
	/// </summary>
	[Fact]
	public void Equality_ComparesEveryMember()
	{
		// Arrange
		TransportDescriptor first = TransportDescriptor.ForSshLike();
		TransportDescriptor second = TransportDescriptor.ForSshLike();
		TransportDescriptor[] changed =
		[
			first with { Key = TestProtocols.TELNET },
			first with { DefaultPort = 2222 },
			first with { RequiresUsername = false },
			first with { AcceptedSecrets = TransportSecretKinds.Password },
			first with { Login = TransportLoginStyle.InBandDialog },
			first with { SupportsFileChannel = false },
			first with { SupportsShelllessConnection = false },
			first with { TelemetryName = NetTillerTelemetryNames.PROTOCOL_OTHER },
			first with { SkipsConfigPreflight = true },
		];

		// Act and Assert
		Assert.Equal(first, second);
		Assert.Equal(first.GetHashCode(), second.GetHashCode());
		Assert.All(changed, other => Assert.NotEqual(first, other));
	}
}
