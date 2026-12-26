// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Cryptography;

namespace GoldBull.Ssh.Server.Separation.Protocol;

// Authentication. Only the first request names the user; the monitor keeps the name, assembles the signed data from its
// own session identifier and verifies every proof itself.

/// <summary>Names the user and the service the client asks for.</summary>
/// <remarks>Specification: none (GoldBull design).</remarks>
internal sealed class SshMonitorAuthBegin : SshMonitorMessage
{
	public override SshMonitorMessageType Type => SshMonitorMessageType.AuthBegin;

	public string UserName { get; set; } = "";

	public string ServiceName { get; set; } = "";

	// The client's name is not UTF-8; the request is refused without a lookup.
	public bool UnreadableName { get; set; }

	public override void Serialize(SshMonitorWire wire)
	{
		UserName = wire.Text(UserName, SshMonitorMaximum.USER);
		ServiceName = wire.Name(ServiceName);
		UnreadableName = wire.Boolean(UnreadableName);
	}
}

/// <summary>Asks whether a key would be accepted.</summary>
internal sealed class SshMonitorAuthKeyQuery : SshMonitorMessage
{
	public override SshMonitorMessageType Type => SshMonitorMessageType.AuthKeyQuery;

	public string Algorithm { get; set; } = "";

	public byte[] KeyBlob { get; set; } = [];

	public override void Serialize(SshMonitorWire wire)
	{
		Algorithm = wire.Name(Algorithm);
		KeyBlob = wire.Bytes(KeyBlob, SshMonitorMaximum.KEY_BLOB, minimum: 1);
	}
}

/// <summary>A signature of a key of the user.</summary>
internal sealed class SshMonitorAuthPublicKey : SshMonitorMessage
{
	public override SshMonitorMessageType Type => SshMonitorMessageType.AuthPublicKey;

	public string Algorithm { get; set; } = "";

	public byte[] KeyBlob { get; set; } = [];

	public byte[] Signature { get; set; } = [];

	public override void Serialize(SshMonitorWire wire)
	{
		Algorithm = wire.Name(Algorithm);
		KeyBlob = wire.Bytes(KeyBlob, SshMonitorMaximum.KEY_BLOB, minimum: 1);
		Signature = wire.Bytes(Signature, SshMonitorMaximum.SIGNATURE, minimum: 1);
	}
}

/// <summary>A signature of a client host.</summary>
internal sealed class SshMonitorAuthHostBased : SshMonitorMessage
{
	public override SshMonitorMessageType Type => SshMonitorMessageType.AuthHostBased;

	public string Algorithm { get; set; } = "";

	public byte[] KeyBlob { get; set; } = [];

	public string ClientHost { get; set; } = "";

	/// <summary>Gets or sets the name of the user on the client host, not of the account logged in to.</summary>
	public string ClientUser { get; set; } = "";

	public byte[] Signature { get; set; } = [];

	public override void Serialize(SshMonitorWire wire)
	{
		Algorithm = wire.Name(Algorithm);
		KeyBlob = wire.Bytes(KeyBlob, SshMonitorMaximum.KEY_BLOB, minimum: 1);
		ClientHost = wire.Text(ClientHost, SshMonitorMaximum.HOST);
		ClientUser = wire.Text(ClientUser, SshMonitorMaximum.USER);
		Signature = wire.Bytes(Signature, SshMonitorMaximum.SIGNATURE, minimum: 1);
	}
}

/// <summary>A password, with a new one when the client changes it. Passwords are UTF-8 bytes so they can be erased.</summary>
internal sealed class SshMonitorAuthPassword : SshMonitorMessage
{
	public override SshMonitorMessageType Type => SshMonitorMessageType.AuthPassword;

	public byte[] Password { get; set; } = [];

	/// <summary>Gets or sets whether the client asks to change its password; a new one may be empty.</summary>
	public bool Change { get; set; }

	/// <summary>Gets or sets the new password of a change.</summary>
	public byte[] NewPassword { get; set; } = [];

	public override void Serialize(SshMonitorWire wire)
	{
		Change = wire.Boolean(Change);
		Password = wire.Bytes(Password, SshMonitorMaximum.PASSWORD);
		NewPassword = wire.Bytes(NewPassword, SshMonitorMaximum.PASSWORD);
	}

	public override void Erase()
	{
		CryptographicOperations.ZeroMemory(Password);
		CryptographicOperations.ZeroMemory(NewPassword);
	}
}

/// <summary>Starts a keyboard-interactive conversation, which the monitor holds.</summary>
internal sealed class SshMonitorAuthInteractive : SshMonitorMessage
{
	public override SshMonitorMessageType Type => SshMonitorMessageType.AuthInteractive;

	public string Language { get; set; } = "";

	public string Submethods { get; set; } = "";

	public override void Serialize(SshMonitorWire wire)
	{
		Language = wire.Text(Language, SshMonitorMaximum.NAME);
		Submethods = wire.Text(Submethods, SshMonitorMaximum.TEXT);
	}
}

/// <summary>The answers to the prompts, as UTF-8 bytes.</summary>
internal sealed class SshMonitorAuthInteractiveAnswer : SshMonitorMessage
{
	public override SshMonitorMessageType Type => SshMonitorMessageType.AuthInteractiveAnswer;

	public byte[][] Answers { get; set; } = [];

	public override void Serialize(SshMonitorWire wire) =>
		Answers = wire.Blobs(Answers, SshMonitorMaximum.PROMPTS, SshMonitorMaximum.ROUND);

	public override void Erase()
	{
		foreach (byte[]? answer in Answers)
		{
			CryptographicOperations.ZeroMemory(answer);
		}
	}
}

/// <summary>What a step of a GSS-API exchange is.</summary>
internal enum SshMonitorGssStep : byte
{
	Start = 1,
	Token = 2,
	ErrorToken = 3,
	Complete = 4,
	MessageIntegrityCode = 5,
}

/// <summary>A step of a GSS-API exchange; the context lives in the monitor.</summary>
internal sealed class SshMonitorAuthGss : SshMonitorMessage
{
	public override SshMonitorMessageType Type => SshMonitorMessageType.AuthGss;

	public SshMonitorGssStep Step { get; set; } = SshMonitorGssStep.Start;

	public byte[] Data { get; set; } = [];

	public override void Serialize(SshMonitorWire wire)
	{
		Step = wire.Choice(Step);
		Data = wire.Bytes(Data, SshMonitorMaximum.TOKEN);
	}
}

/// <summary>A request or message of an authentication method that the host registered, or of "none".</summary>
internal sealed class SshMonitorAuthCustom : SshMonitorMessage
{
	public override SshMonitorMessageType Type => SshMonitorMessageType.AuthCustom;

	public string Method { get; set; } = "";

	/// <summary>Gets or sets the message number; zero for the request itself.</summary>
	public byte Number { get; set; }

	public byte[] Fields { get; set; } = [];

	public override void Serialize(SshMonitorWire wire)
	{
		Method = wire.Name(Method);
		Number = wire.Byte(Number);
		Fields = wire.Bytes(Fields, SshMonitorMaximum.FIELDS);
	}

	public override void Erase() => CryptographicOperations.ZeroMemory(Fields);
}

/// <summary>How an authentication request ended.</summary>
internal enum SshMonitorAuthOutcome : byte
{
	Success = 1,
	Failure = 2,
	PartialSuccess = 3,
	KeyAccepted = 4,
	PasswordChangeRequired = 5,
}

/// <summary>The monitor's answer to an authentication request.</summary>
internal sealed class SshMonitorAuthResult : SshMonitorMessage
{
	public override SshMonitorMessageType Type => SshMonitorMessageType.AuthResult;

	public SshMonitorAuthOutcome Outcome { get; set; } = SshMonitorAuthOutcome.Failure;

	public string[] Methods { get; set; } = [];

	/// <summary>Gets or sets the account logged in; empty unless the outcome is a success.</summary>
	public string UserName { get; set; } = "";

	/// <summary>Gets or sets the text of a password change request.</summary>
	public string Prompt { get; set; } = "";

	public override void Serialize(SshMonitorWire wire)
	{
		Outcome = wire.Choice(Outcome);
		Methods = wire.Names(Methods, SshMonitorMaximum.METHODS);
		UserName = wire.Text(UserName, SshMonitorMaximum.USER);
		Prompt = wire.Text(Prompt, SshMonitorMaximum.ROUND);
	}
}

/// <summary>One prompt of a keyboard-interactive request.</summary>
internal sealed class SshMonitorPrompt : SshMonitorPart
{
	public string Text { get; set; } = "";

	public bool Echo { get; set; }

	public override void Serialize(SshMonitorWire wire)
	{
		Text = wire.Text(Text, SshMonitorMaximum.ROUND);
		Echo = wire.Boolean(Echo);
	}
}

/// <summary>The prompts the client is to answer.</summary>
internal sealed class SshMonitorAuthPrompt : SshMonitorMessage
{
	public override SshMonitorMessageType Type => SshMonitorMessageType.AuthPrompt;

	public string Name { get; set; } = "";

	public string Instruction { get; set; } = "";

	public SshMonitorPrompt[] Prompts { get; set; } = [];

	public override void Serialize(SshMonitorWire wire)
	{
		Name = wire.Text(Name, SshMonitorMaximum.ROUND);
		Instruction = wire.Text(Instruction, SshMonitorMaximum.ROUND);
		Prompts = wire.Parts(Prompts, SshMonitorMaximum.PROMPTS);
	}
}

/// <summary>A message of a running exchange to be sent to the client, such as a GSS token.</summary>
internal sealed class SshMonitorAuthContinue : SshMonitorMessage
{
	public override SshMonitorMessageType Type => SshMonitorMessageType.AuthContinue;

	public byte Number { get; set; }

	public byte[] Data { get; set; } = [];

	public override void Serialize(SshMonitorWire wire)
	{
		Number = wire.Byte(Number);
		Data = wire.Bytes(Data, SshMonitorMaximum.TOKEN);
	}
}
