// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers;
using System.Security.Cryptography;
using System.Text;

using GoldBull.Ssh.Models;
using GoldBull.Ssh.Protocol.Authentication;
using GoldBull.Ssh.Protocol.Packets;
using GoldBull.Ssh.Server.Separation.Protocol;

namespace GoldBull.Ssh.Server.Separation.Dispatch;

// The requests of an authentication, turned back into the messages a client would have sent, so that the authority counts,
// records and verifies them as it does in one process.
// Specification: RFC 4252 sections 5, 7, 8 and 9; RFC 4256 section 3.4; RFC 4462 section 3.
internal sealed partial class SshMonitorDispatcher
{
	private const string PUBLIC_KEY = "publickey";
	private const string PASSWORD = "password";
	private const string INTERACTIVE = "keyboard-interactive";
	private const string HOST_BASED = "hostbased";
	private const string GSS = "gssapi-with-mic";

	// The numbers a method reads (RFC 4252 section 6). Any other would be read as something else than a step of it.
	private const byte FIRST_METHOD_MESSAGE = 60;
	private const byte LAST_METHOD_MESSAGE = 79;

	// The name and service of the request that runs, which only AuthBegin sets.
	private string _userName = "";
	private string _serviceName = "";
	private bool _unreadableName;

	private async ValueTask BeginAuthenticationAsync(SshMonitorAuthBegin begin, CancellationToken cancellationToken)
	{
		_userName = begin.UserName;
		_serviceName = begin.ServiceName;
		_unreadableName = begin.UnreadableName;
		await SendAsync(new SshMonitorDone { Correlation = begin.Correlation }, cancellationToken).ConfigureAwait(false);
	}

	private async ValueTask<bool> TakeAuthenticationAsync(SshMonitorMessage request)
	{
		if (MessageOf(request) is not { } message)
		{
			await _gate.ViolateAsync(SshMonitorViolation.Malformed, request.Type).ConfigureAwait(false);

			return false;
		}

		if (_turns.Writer.TryWrite(new Turn(request.Correlation, request.Type, _userName, message)))
		{
			return true;
		}

		Zero(message);
		await _gate.ViolateAsync(SshMonitorViolation.OutOfState, request.Type).ConfigureAwait(false);

		return false;
	}

	private SshMessage? MessageOf(SshMonitorMessage request)
	{
		switch (request)
		{
			case SshMonitorAuthKeyQuery query:
				return Request(PUBLIC_KEY, SshAuthenticationFields.PublicKey(
					new SshPublicKeyFields { Algorithm = query.Algorithm, PublicKey = query.KeyBlob }));
			case SshMonitorAuthPublicKey key:
				return Request(PUBLIC_KEY, SshAuthenticationFields.PublicKey(
					new SshPublicKeyFields { Algorithm = key.Algorithm, PublicKey = key.KeyBlob, Signature = key.Signature }));
			case SshMonitorAuthHostBased host:
				return Request(HOST_BASED, SshAuthenticationFields.HostBased(new SshHostBasedFields
				{
					Algorithm = host.Algorithm,
					HostKey = host.KeyBlob,
					ClientHostName = host.ClientHost,
					ClientUserName = host.ClientUser,
					Signature = host.Signature,
				}));
			case SshMonitorAuthPassword password:
				return Request(PASSWORD, PasswordFields(password.Password, password.Change ? password.NewPassword : null));
			case SshMonitorAuthInteractive interactive:
				return Request(INTERACTIVE, SshAuthenticationFields.KeyboardInteractive(interactive.Submethods, interactive.Language));
			case SshMonitorAuthInteractiveAnswer answer:
				return Answers(answer.Answers);
			case SshMonitorAuthGss gss:
				return gss.Step switch
				{
					SshMonitorGssStep.Start => Request(GSS, gss.Data.ToArray()),
					// RFC 4462: token 61, exchange complete 63, error token 65, integrity code 66.
					SshMonitorGssStep.Token => new SshMessage(61, gss.Data.ToArray()),
					SshMonitorGssStep.Complete => new SshMessage(63, gss.Data.ToArray()),
					SshMonitorGssStep.ErrorToken => new SshMessage(65, gss.Data.ToArray()),
					SshMonitorGssStep.MessageIntegrityCode => new SshMessage(66, gss.Data.ToArray()),
					_ => null,
				};
			case SshMonitorAuthCustom custom when custom.Number == 0:
				return Request(custom.Method, custom.Fields.ToArray());
			case SshMonitorAuthCustom { Number: >= FIRST_METHOD_MESSAGE and <= LAST_METHOD_MESSAGE } custom:
				return new SshMessage(custom.Number, custom.Fields.ToArray());
			default:
				return null;
		}
	}

	// The fields are copied into the message, which the authentication erases.
	private SshMessage Request(string method, byte[] fields)
	{
		SshMessage message = _unreadableName
			? Unreadable(method, fields)
			: SshAuthenticationMessages.Request(
				new SshAuthenticationRequest { UserName = _userName, ServiceName = _serviceName, MethodName = method, MethodFields = fields });
		CryptographicOperations.ZeroMemory(fields);

		return message;
	}

	// A request whose name is not UTF-8 either, so that the authority refuses it as it does in one process.
	private SshMessage Unreadable(string method, byte[] fields)
	{
		ArrayBufferWriter<byte> body = new(64 + _serviceName.Length + method.Length + fields.Length);
		SshDataWriter writer = new(body);
		writer.WriteString([0xff]);
		writer.WriteString(_serviceName);
		writer.WriteString(method);
		body.Write(fields);

		return new SshMessage(SshMessageNumbers.USERAUTH_REQUEST, body.WrittenMemory);
	}

	// Written into arrays of exactly their size, so that no copy of a password is left behind by a buffer that grew.
	private static byte[] PasswordFields(byte[] password, byte[]? newPassword)
	{
		byte[] fields = new byte[1 + sizeof(uint) + password.Length + (newPassword is null ? 0 : sizeof(uint) + newPassword.Length)];
		fields[0] = newPassword is null ? (byte)0 : (byte)1;
		int written = 1 + WriteString(fields.AsSpan(1), password);

		if (newPassword is not null)
		{
			_ = WriteString(fields.AsSpan(written), newPassword);
		}

		return fields;
	}

	// RFC 4256 section 3.4: the number of answers and then each.
	private static SshMessage Answers(byte[][] answers)
	{
		byte[] body = new byte[sizeof(uint) + answers.Sum(static answer => sizeof(uint) + answer.Length)];
		System.Buffers.Binary.BinaryPrimitives.WriteUInt32BigEndian(body, (uint)answers.Length);
		int written = sizeof(uint);

		foreach (byte[] answer in answers)
		{
			written += WriteString(body.AsSpan(written), answer);
		}

		return new SshMessage(61, body);
	}

	private static int WriteString(Span<byte> destination, ReadOnlySpan<byte> value)
	{
		System.Buffers.Binary.BinaryPrimitives.WriteUInt32BigEndian(destination, (uint)value.Length);
		value.CopyTo(destination[sizeof(uint)..]);

		return sizeof(uint) + value.Length;
	}
}
