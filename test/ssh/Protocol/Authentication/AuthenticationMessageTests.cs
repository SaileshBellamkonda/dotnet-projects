// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

namespace GoldBull.Ssh.Protocol.Authentication;

/// <summary>
/// The authentication messages and method fields (RFC 4252 sections 5 to 9; RFC 4256 sections 3 and 5) and the service
/// request before them (RFC 4253 section 10). Expected bytes come from the peer's writer, not from the library.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class AuthenticationMessageTests
{
	private const string SERVICE = "ssh-connection";
	private const string ALGORITHM = "ecdsa-sha2-nistp256";

	private static readonly byte[] _key = [1, 2, 3, 4];
	private static readonly byte[] _signature = [5, 6, 7];
	private static readonly byte[] _session = [9, 8, 7, 6];
	private static readonly byte[] _notUtf8 = [0x61, 0xc3, 0x28];

	private static string[] MessageNames =>
	[
		"request",
		"failure",
		"success",
		"banner",
		"public key accepted",
		"password change request",
		"information request",
		"information response",
	];

	private static string[] FieldNames => ["publickey", "password", "hostbased", "keyboard-interactive"];

	[Fact]
	[Trait("Case", "TC-AUTHMSG-001")]
	public void Request_HasTheNamesAndThenTheMethodFields()
	{
		byte[] fields = [1, 0, 0, 0, 0];
		SshAuthenticationRequest request = new() { UserName = "älice", ServiceName = SERVICE, MethodName = "method@goldbull.test", MethodFields = fields };

		SshMessage message = SshAuthenticationMessages.Request(request);
		SshAuthenticationRequest read = SshAuthenticationMessages.ParseRequest(message);

		AssertMessage(50, new PeerDataWriter().WriteString("älice").WriteString(SERVICE).WriteString("method@goldbull.test").WriteRaw(fields), message);
		Assert.Equal(("älice", SERVICE, "method@goldbull.test"), (read.UserName, read.ServiceName, read.MethodName));
		Assert.Equal(fields, read.MethodFields.ToArray());
	}

	[Theory]
	[InlineData(true, "publickey", "password")]
	[InlineData(false)]
	[Trait("Case", "TC-AUTHMSG-002")]
	public void Failure_HasTheMethodsAndPartialSuccess(bool partialSuccess, params string[] methods)
	{
		SshMessage message = SshAuthenticationMessages.Failure(methods, partialSuccess);
		SshAuthenticationFailure read = SshAuthenticationMessages.ParseFailure(message);

		AssertMessage(51, new PeerDataWriter().WriteNameList(methods).WriteBoolean(partialSuccess), message);
		Assert.Equal(methods, read.Methods);
		Assert.Equal(partialSuccess, read.PartialSuccess);
	}

	[Fact]
	[Trait("Case", "TC-AUTHMSG-003")]
	public void Success_HasNoFields()
	{
		SshMessage message = SshAuthenticationMessages.Success();

		AssertMessage(52, new PeerDataWriter(), message);
		SshAuthenticationMessages.ParseSuccess(message);
	}

	[Fact]
	[Trait("Case", "TC-AUTHMSG-004")]
	public void Banner_HasTheTextAndItsLanguage()
	{
		const string TEXT = "Zugang nur für Befugte\r\nZweite Zeile\r\n";

		SshMessage message = SshAuthenticationMessages.Banner(TEXT, "de");
		SshAuthenticationBanner read = SshAuthenticationMessages.ParseBanner(message);

		AssertMessage(53, new PeerDataWriter().WriteString(TEXT).WriteString("de"), message);
		Assert.Equal((TEXT, "de"), (read.Message, read.LanguageTag));
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	[Trait("Case", "TC-AUTHMSG-005")]
	public void PublicKeyFields_AreAQueryOrASignedRequest(bool withSignature)
	{
		// Without the cast a null array becomes an empty signature, not no signature.
		SshPublicKeyFields fields = new() { Algorithm = ALGORITHM, PublicKey = _key, Signature = withSignature ? _signature : (ReadOnlyMemory<byte>?)null };
		PeerDataWriter expected = new PeerDataWriter().WriteBoolean(withSignature).WriteString(ALGORITHM).WriteString(_key);

		if (withSignature)
		{
			expected.WriteString(_signature);
		}

		byte[] written = SshAuthenticationFields.PublicKey(fields);
		SshPublicKeyFields read = SshAuthenticationFields.ParsePublicKey(written);

		Assert.Equal(expected.ToArray(), written);
		Assert.Equal(ALGORITHM, read.Algorithm);
		Assert.Equal(_key, read.PublicKey.ToArray());
		Assert.Equal(withSignature ? _signature : null, read.Signature?.ToArray());
	}

	[Fact]
	[Trait("Case", "TC-AUTHMSG-006")]
	public void PublicKeyAccepted_RepeatsTheAlgorithmAndTheKey()
	{
		SshMessage message = SshAuthenticationMessages.PublicKeyAccepted(ALGORITHM, _key);
		SshPublicKeyFields read = SshAuthenticationMessages.ParsePublicKeyAccepted(message);

		AssertMessage(60, new PeerDataWriter().WriteString(ALGORITHM).WriteString(_key), message);
		Assert.Equal(ALGORITHM, read.Algorithm);
		Assert.Equal(_key, read.PublicKey.ToArray());
		Assert.Null(read.Signature);
	}

	[Fact]
	[Trait("Case", "TC-AUTHMSG-007")]
	public void PublicKeySignedData_HasEveryRequestField()
	{
		byte[] data = SshAuthenticationFields.PublicKeySignedData(_session, "alice", SERVICE, ALGORITHM, _key);

		Assert.Equal(
			new PeerDataWriter()
				.WriteString(_session)
				.WriteByte(50)
				.WriteString("alice")
				.WriteString(SERVICE)
				.WriteString("publickey")
				.WriteBoolean(true)
				.WriteString(ALGORITHM)
				.WriteString(_key)
				.ToArray(),
			data);
	}

	[Theory]
	[InlineData("pässword", null)]
	[InlineData("pässword", "ñew one")]
	[Trait("Case", "TC-AUTHMSG-008")]
	public void PasswordFields_AreInUtf8(string password, string? newPassword)
	{
		SshPasswordFields fields = new()
		{
			Password = password.AsMemory(),
			NewPassword = newPassword is null ? (ReadOnlyMemory<char>?)null : newPassword.AsMemory(),
		};
		PeerDataWriter expected = new PeerDataWriter().WriteBoolean(newPassword is not null).WriteString(password);

		if (newPassword is not null)
		{
			expected.WriteString(newPassword);
		}

		byte[] written = SshAuthenticationFields.Password(fields);
		SshPasswordFields? read = SshAuthenticationFields.ParsePassword(written);

		Assert.Equal(expected.ToArray(), written);
		Assert.NotNull(read);
		Assert.Equal(password, read.Password.ToString());
		Assert.Equal(newPassword, read.NewPassword?.ToString());
	}

	[Fact]
	[Trait("Case", "TC-AUTHMSG-009")]
	public void PasswordChangeRequest_HasThePromptAndItsLanguage()
	{
		SshMessage message = SshAuthenticationMessages.PasswordChangeRequest("Ihr Passwort ist abgelaufen", "de");
		SshPasswordChangeRequest read = SshAuthenticationMessages.ParsePasswordChangeRequest(message);

		AssertMessage(60, new PeerDataWriter().WriteString("Ihr Passwort ist abgelaufen").WriteString("de"), message);
		Assert.Equal(("Ihr Passwort ist abgelaufen", "de"), (read.Prompt, read.LanguageTag));
	}

	[Fact]
	[Trait("Case", "TC-AUTHMSG-010")]
	public void HostBasedFields_NameTheHostAndTheUserThere()
	{
		SshHostBasedFields fields = HostBased() with { Signature = _signature };

		byte[] written = SshAuthenticationFields.HostBased(fields);
		SshHostBasedFields read = SshAuthenticationFields.ParseHostBased(written);

		Assert.Equal(HostBasedWriter(new PeerDataWriter()).WriteString(_signature).ToArray(), written);
		Assert.Equal((ALGORITHM, "client.example", "carol"), (read.Algorithm, read.ClientHostName, read.ClientUserName));
		Assert.Equal(_key, read.HostKey.ToArray());
		Assert.Equal(_signature, read.Signature.ToArray());
	}

	[Fact]
	[Trait("Case", "TC-AUTHMSG-011")]
	public void HostBasedSignedData_LeavesTheSignatureOut()
	{
		byte[] data = SshAuthenticationFields.HostBasedSignedData(_session, "alice", SERVICE, HostBased() with { Signature = _signature });

		PeerDataWriter head = new PeerDataWriter()
			.WriteString(_session)
			.WriteByte(50)
			.WriteString("alice")
			.WriteString(SERVICE)
			.WriteString("hostbased");
		Assert.Equal(HostBasedWriter(head).ToArray(), data);
	}

	[Theory]
	[InlineData("", "")]
	[InlineData("pam,otp", "")]
	[Trait("Case", "TC-AUTHMSG-012")]
	public void KeyboardInteractiveFields_AreTheLanguageAndTheSubmethods(string submethods, string languageTag)
	{
		byte[] written = SshAuthenticationFields.KeyboardInteractive(submethods, languageTag);
		SshKeyboardInteractiveFields read = SshAuthenticationFields.ParseKeyboardInteractive(written);

		Assert.Equal(new PeerDataWriter().WriteString(languageTag).WriteString(submethods).ToArray(), written);
		Assert.Equal((submethods, languageTag), (read.Submethods, read.LanguageTag));
	}

	[Theory]
	[InlineData("Login", "Enter both", 2)]
	[InlineData("", "", 0)]
	[Trait("Case", "TC-AUTHMSG-013")]
	public void InformationRequest_HasThePromptsWithTheirEchoFlags(string name, string instruction, int count)
	{
		SshPrompt[] prompts = [.. ((SshPrompt[])[new("Password: ", Echo: false), new("Code: ", Echo: true)]).Take(count)];
		SshPromptRound round = new() { Name = name, Instruction = instruction, Prompts = prompts };
		PeerDataWriter expected = new PeerDataWriter().WriteString(name).WriteString(instruction).WriteString("").WriteUInt32((uint)count);

		foreach (SshPrompt prompt in prompts)
		{
			expected.WriteString(prompt.Text).WriteBoolean(prompt.Echo);
		}

		SshMessage message = SshAuthenticationMessages.InformationRequest(round);
		SshPromptRound read = SshAuthenticationMessages.ParseInformationRequest(message);

		AssertMessage(60, expected, message);
		Assert.Equal((name, instruction), (read.Name, read.Instruction));
		Assert.Equal(prompts, read.Prompts);
	}

	[Theory]
	[InlineData("first", "")]
	[InlineData]
	[Trait("Case", "TC-AUTHMSG-014")]
	public void InformationResponse_HasTheAnswersInOrder(params string[] answers)
	{
		ArgumentNullException.ThrowIfNull(answers);
		PeerDataWriter expected = new PeerDataWriter().WriteUInt32((uint)answers.Length);

		foreach (string answer in answers)
		{
			expected.WriteString(answer);
		}

		SshMessage message = SshAuthenticationMessages.InformationResponse([.. answers.Select(static answer => answer.ToCharArray())]);
		IReadOnlyList<char[]> read = SshAuthenticationMessages.ParseInformationResponse(message);

		AssertMessage(61, expected, message);
		Assert.Equal(answers, read.Select(static answer => new string(answer)));
	}

	[Theory]
	[MemberData(nameof(FormsWithFields))]
	[Trait("Case", "TC-AUTHMSG-015")]
	public void CutShortOrOverlong_IsRefused(string form)
	{
		(byte number, byte[] body) = Sample(form);

		for (int length = 0; length < body.Length; length++)
		{
			AssertRefused(form, number, body[..length]);
		}

		if (form is not ("success" or "publickey" or "password" or "information response"))
		{
			AssertRefused(form, number, [0x7f, 0xff, 0xff, 0xff, .. body.AsSpan(4)]);
		}

		if (form is "publickey" or "password")
		{
			AssertRefused(form, number, [body[0], 0x7f, 0xff, 0xff, 0xff, .. body.AsSpan(5)]);
		}
	}

	[Theory]
	[InlineData("information request")]
	[InlineData("information response")]
	[Trait("Case", "TC-AUTHMSG-016")]
	public void CountBeyondTheData_IsRefusedBeforeAllocation(string form)
	{
		PeerDataWriter body = form == "information request"
			? new PeerDataWriter().WriteString("").WriteString("").WriteString("")
			: new PeerDataWriter();
		byte[] message = body.WriteUInt32(uint.MaxValue).ToArray();
		byte number = (byte)(form == "information request" ? 60 : 61);
		long before = GC.GetAllocatedBytesForCurrentThread();

		AssertRefused(form, number, message);

		// An exception and its message fit in far less than this.
		Assert.InRange(GC.GetAllocatedBytesForCurrentThread() - before, 0, 1024 * 1024);
	}

	[Fact]
	[Trait("Case", "TC-AUTHMSG-017")]
	public void EmptyPrompt_IsRefused()
	{
		byte[] body = new PeerDataWriter().WriteString("n").WriteString("i").WriteString("").WriteUInt32(1).WriteString("").WriteBoolean(false).ToArray();

		AssertRefused("information request", 60, body);
		Assert.ThrowsAny<ArgumentException>(() => SshAuthenticationMessages.InformationRequest(
			new SshPromptRound { Prompts = [new SshPrompt(string.Empty, Echo: false)] }));
	}

	[Fact]
	[Trait("Case", "TC-AUTHMSG-018")]
	public void TextThatIsNotUtf8_IsReadWithoutIt()
	{
		byte[] request = new PeerDataWriter().WriteString(_notUtf8).WriteString(SERVICE).WriteString("none").ToArray();

		SshAuthenticationRequest read = SshAuthenticationMessages.ParseRequest(new SshMessage(50, request));

		Assert.Null(read.UserName);
		Assert.Equal((SERVICE, "none"), (read.ServiceName, read.MethodName));
		Assert.Null(SshAuthenticationFields.ParsePassword(new PeerDataWriter().WriteBoolean(false).WriteString(_notUtf8).ToArray()));
		Assert.Null(SshAuthenticationFields.ParsePassword(new PeerDataWriter().WriteBoolean(true).WriteString("old").WriteString(_notUtf8).ToArray()));
	}

	[Theory]
	[MemberData(nameof(Messages))]
	[Trait("Case", "TC-AUTHMSG-019")]
	public void AnotherNumber_IsRefused(string form)
	{
		(byte number, byte[] body) = Sample(form);

		AssertRefused(form, (byte)(number + 1), body);
	}

	[Theory]
	[MemberData(nameof(FormsThatEnd))]
	[Trait("Case", "TC-AUTHMSG-020")]
	public void ByteLeftOver_IsRefused(string form)
	{
		(byte number, byte[] body) = Sample(form);

		AssertRefused(form, number, [.. body, 0]);
	}

	[Theory]
	[InlineData(5)]
	[InlineData(6)]
	[Trait("Case", "TC-AUTHMSG-021")]
	public void ServiceRequestAndAccept_NameTheService(byte number)
	{
		const string AUTHENTICATION = "ssh-userauth";

		byte[] payload = number == 5 ? SshTransportMessages.ServiceRequest(AUTHENTICATION) : SshTransportMessages.ServiceAccept(AUTHENTICATION);
		string read = number == 5 ? SshTransportMessages.ParseServiceRequest(payload) : SshTransportMessages.ParseServiceAccept(payload);

		Assert.Equal(new PeerDataWriter().WriteByte(number).WriteString(AUTHENTICATION).ToArray(), payload);
		Assert.Equal(AUTHENTICATION, read);
	}

	/// <summary>Gets the names of the messages.</summary>
	public static TheoryData<string> Messages() => new(MessageNames);

	/// <summary>Gets the messages and method fields that have something to cut; a success has no fields.</summary>
	public static TheoryData<string> FormsWithFields() => new(MessageNames.Concat(FieldNames).Where(static form => form != "success"));

	/// <summary>
	/// Gets the messages and method fields after which nothing may follow. What follows a request's method name belongs to
	/// the method, so only the method's reader can see a byte too many.
	/// </summary>
	public static TheoryData<string> FormsThatEnd() => new(MessageNames.Concat(FieldNames).Where(static form => form != "request"));

	private static SshHostBasedFields HostBased() =>
		new() { Algorithm = ALGORITHM, HostKey = _key, ClientHostName = "client.example", ClientUserName = "carol" };

	private static PeerDataWriter HostBasedWriter(PeerDataWriter writer) =>
		writer.WriteString(ALGORITHM).WriteString(_key).WriteString("client.example").WriteString("carol");

	/// <summary>Gets a well-formed message or set of method fields, written by the peer; fields have number 0.</summary>
	private static (byte Number, byte[] Body) Sample(string form)
	{
		PeerDataWriter writer = new();
		(byte number, PeerDataWriter body) = form switch
		{
			"request" => ((byte)50, writer.WriteString("alice").WriteString(SERVICE).WriteString("none")),
			"failure" => ((byte)51, writer.WriteNameList("publickey").WriteBoolean(false)),
			"success" => ((byte)52, writer),
			"banner" => ((byte)53, writer.WriteString("text").WriteString("")),
			"public key accepted" => ((byte)60, writer.WriteString(ALGORITHM).WriteString(_key)),
			"password change request" => ((byte)60, writer.WriteString("prompt").WriteString("")),
			"information request" => ((byte)60, writer.WriteString("n").WriteString("i").WriteString("").WriteUInt32(1).WriteString("p").WriteBoolean(true)),
			"information response" => ((byte)61, writer.WriteUInt32(1).WriteString("answer")),
			"publickey" => ((byte)0, writer.WriteBoolean(true).WriteString(ALGORITHM).WriteString(_key).WriteString(_signature)),
			"password" => ((byte)0, writer.WriteBoolean(false).WriteString("password")),
			"hostbased" => ((byte)0, HostBasedWriter(writer).WriteString(_signature)),
			_ => ((byte)0, writer.WriteString("").WriteString("pam")),
		};

		return (number, body.ToArray());
	}

	/// <summary>Reads the body with the reader of the form and expects a protocol error.</summary>
	private static void AssertRefused(string form, byte number, byte[] body)
	{
		SshMessage message = new(number, body);
		SshException exception = Assert.Throws<SshException>(() =>
		{
			object? read = form switch
			{
				"request" => SshAuthenticationMessages.ParseRequest(message),
				"failure" => SshAuthenticationMessages.ParseFailure(message),
				"success" => Checked(message),
				"banner" => SshAuthenticationMessages.ParseBanner(message),
				"public key accepted" => SshAuthenticationMessages.ParsePublicKeyAccepted(message),
				"password change request" => SshAuthenticationMessages.ParsePasswordChangeRequest(message),
				"information request" => SshAuthenticationMessages.ParseInformationRequest(message),
				"information response" => SshAuthenticationMessages.ParseInformationResponse(message),
				"publickey" => SshAuthenticationFields.ParsePublicKey(body),
				"password" => SshAuthenticationFields.ParsePassword(body),
				"hostbased" => SshAuthenticationFields.ParseHostBased(body),
				_ => SshAuthenticationFields.ParseKeyboardInteractive(body),
			};
		});

		Assert.Equal(SshDisconnectReason.ProtocolError, exception.DisconnectReason);
	}

	private static object? Checked(SshMessage message)
	{
		SshAuthenticationMessages.ParseSuccess(message);

		return null;
	}

	private static void AssertMessage(byte number, PeerDataWriter body, SshMessage message)
	{
		Assert.Equal(number, message.Number);
		Assert.Equal(body.ToArray(), message.Body.ToArray());
	}
}
