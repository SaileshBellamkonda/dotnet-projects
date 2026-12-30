// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.DirectoryServices.Protocols;
using System.Net;

namespace GoldBull.Workflow.Steps.Ldap.Internal;

/// <summary>A session over the LDAP client of the framework, which uses <c>libldap</c> on Linux and macOS.</summary>
/// <remarks>Referrals are not followed and aliases are not dereferenced: either could leave the allowed trees.</remarks>
internal sealed class LdapSession : ILdapSession
{
	private readonly LdapConnection _connection;
	private readonly TimeSpan _timeout;

	private LdapSession(LdapConnection connection, TimeSpan timeout)
	{
		_connection = connection;
		_timeout = timeout;
	}

	public static async Task<ILdapSession> OpenAsync(LdapSettings settings, CancellationToken cancellationToken)
	{
		LdapConnection? connection = null;
		Task? signIn = null;
		bool opened = false;
		try
		{
			connection = Create(settings);
			LdapConnection bound = connection;

			// Both block, and the time limit of the client is not honoured everywhere
			signIn = Task.Run(
				() =>
				{
					if (settings.Tls == LdapTlsMode.StartTls)
					{
						StartTls(bound);
					}

					bound.Bind();
				},
				CancellationToken.None);
			await signIn.WaitAsync(settings.Timeout, cancellationToken).ConfigureAwait(false);
			opened = true;
			return new LdapSession(connection, settings.Timeout);
		}
		catch (LdapException exception)
		{
			ConnectionFailureReason reason = exception.ErrorCode == LdapReply.INVALID_CREDENTIALS
				? ConnectionFailureReason.Unauthorized
				: ConnectionFailureReason.Unreachable;
			throw new LdapSessionException(reason, $"{exception.Message} {exception.ServerErrorMessage}");
		}
		catch (DirectoryException exception)
		{
			throw new LdapSessionException(ConnectionFailureReason.Rejected, exception.Message);
		}
		catch (TimeoutException)
		{
			throw new LdapSessionException(ConnectionFailureReason.Timeout, "The server did not answer in time.");
		}
		catch (Exception exception) when (exception is DllNotFoundException or TypeInitializationException)
		{
			throw new LdapSessionException(
				ConnectionFailureReason.RequestRefused,
				"The LDAP client library of the system, libldap, cannot be loaded: install it on the worker (the package libldap2 on Debian).");
		}
		catch (PlatformNotSupportedException)
		{
			throw new LdapSessionException(ConnectionFailureReason.RequestRefused, "This platform does not support a setting of the connection.");
		}
		finally
		{
			if (!opened && connection is not null)
			{
				// A sign in that was given up still uses the connection, which goes when it ends
				LdapConnection left = connection;
				_ = (signIn ?? Task.CompletedTask).ContinueWith(_ => left.Dispose(), CancellationToken.None, TaskContinuationOptions.None, TaskScheduler.Default);
			}
		}
	}

	// The client connects when it first binds or sends, and starting TLS does neither: called first, TLS would be started with the default
	// server of the system. So a request that holds nothing goes first, without a bind, which opens the connection to the right server.
	private static void StartTls(LdapConnection connection)
	{
		try
		{
			_ = connection.SendRequest(new SearchRequest(string.Empty, "(objectClass=*)", SearchScope.Base, "1.1"));
		}
		catch (DirectoryOperationException)
		{
			// A server may refuse it before a bind; the connection is open all the same
		}

		connection.SessionOptions.StartTransportLayerSecurity(null);
	}

	public async Task<LdapReply> SearchAsync(
		string baseDn, LdapSearchScopeV1 scope, string filter, IReadOnlyList<string> attributes, int sizeLimit, CancellationToken cancellationToken)
	{
		SearchRequest request = new(
			baseDn,
			filter,
			scope switch
			{
				LdapSearchScopeV1.Base => SearchScope.Base,
				LdapSearchScopeV1.OneLevel => SearchScope.OneLevel,
				_ => SearchScope.Subtree,
			},
			// No name would ask for all attributes; "1.1" asks for none
			attributes.Count == 0 ? ["1.1"] : [.. attributes])
		{
			SizeLimit = sizeLimit,
			TimeLimit = _timeout,
			Aliases = DereferenceAlias.Never,
		};
		return await SendAsync(request, cancellationToken).ConfigureAwait(false);
	}

	public Task<LdapReply> AddAsync(string dn, IReadOnlyList<LdapChange> attributes, CancellationToken cancellationToken)
	{
		AddRequest request = new() { DistinguishedName = dn };
		foreach (LdapChange change in attributes)
		{
			DirectoryAttribute attribute = new() { Name = change.Name };
			foreach (string value in change.Values)
			{
				_ = attribute.Add(value);
			}

			_ = request.Attributes.Add(attribute);
		}

		return SendAsync(request, cancellationToken);
	}

	public Task<LdapReply> ModifyAsync(string dn, IReadOnlyList<LdapChange> changes, CancellationToken cancellationToken)
	{
		ModifyRequest request = new() { DistinguishedName = dn };
		foreach (LdapChange change in changes)
		{
			DirectoryAttributeModification modification = new()
			{
				Name = change.Name,
				Operation = change.Kind switch
				{
					LdapChangeKind.Add => DirectoryAttributeOperation.Add,
					LdapChangeKind.Delete => DirectoryAttributeOperation.Delete,
					_ => DirectoryAttributeOperation.Replace,
				},
			};
			foreach (string value in change.Values)
			{
				_ = modification.Add(value);
			}

			_ = request.Modifications.Add(modification);
		}

		return SendAsync(request, cancellationToken);
	}

	public Task<LdapReply> MoveAsync(string dn, string newParentDn, string relativeDn, CancellationToken cancellationToken)
		=> SendAsync(new ModifyDNRequest(dn, newParentDn, relativeDn), cancellationToken);

	public void Dispose() => _connection.Dispose();

	private static LdapConnection Create(LdapSettings settings)
	{
		LdapConnection connection = new(
			new LdapDirectoryIdentifier(settings.Host, settings.Port), new NetworkCredential(settings.UserName, settings.Password), AuthType.Basic)
		{
			Timeout = settings.Timeout,
			// The password is sent by the one explicit bind only, never again on a connection the client reopens by itself
			AutoBind = false,
		};
		try
		{
			connection.SessionOptions.ProtocolVersion = 3;
			connection.SessionOptions.ReferralChasing = ReferralChasingOptions.None;
			if (settings.CertificateDirectory is { } directory)
			{
				if (OperatingSystem.IsWindows())
				{
					throw new PlatformNotSupportedException();
				}

				connection.SessionOptions.TrustedCertificatesDirectory = directory;
				connection.SessionOptions.StartNewTlsSessionContext();
			}

			if (settings.Tls == LdapTlsMode.Ldaps)
			{
				connection.SessionOptions.SecureSocketLayer = true;
			}

			return connection;
		}
		catch
		{
			connection.Dispose();
			throw;
		}
	}

	private async Task<LdapReply> SendAsync(DirectoryRequest request, CancellationToken cancellationToken)
	{
		IAsyncResult? pending = null;
		Task<DirectoryResponse> send = Task.Factory.FromAsync(
			(callback, state) => pending = _connection.BeginSendRequest(request, _timeout, PartialResultProcessing.NoPartialResultSupport, callback, state),
			_connection.EndSendRequest,
			state: null);
		try
		{
			DirectoryResponse response = await send.WaitAsync(_timeout, cancellationToken).ConfigureAwait(false);
			return Reply(response);
		}
		catch (DirectoryOperationException exception) when (exception.Response is not null)
		{
			return Reply(exception.Response);
		}
		catch (LdapException exception) when (exception.ErrorCode is > 0 and < 81)
		{
			// A result code of the server, which the client reports as its own failure
			return new LdapReply(exception.ErrorCode, $"{exception.Message} {exception.ServerErrorMessage}", []);
		}
		catch (LdapException exception)
		{
			throw new LdapSessionException(ConnectionFailureReason.Unreachable, exception.Message);
		}
		catch (Exception exception) when (exception is TimeoutException or OperationCanceledException && pending is not null)
		{
			_connection.Abort(pending);
			throw;
		}
	}

	private static LdapReply Reply(DirectoryResponse response)
	{
		List<LdapRecord> records = [];
		if (response is SearchResponse search)
		{
			foreach (SearchResultEntry entry in search.Entries)
			{
				Dictionary<string, IReadOnlyList<byte[]>> attributes = new(StringComparer.OrdinalIgnoreCase);
				foreach (DirectoryAttribute attribute in entry.Attributes.Values)
				{
					attributes[attribute.Name] = (byte[][])attribute.GetValues(typeof(byte[]));
				}

				records.Add(new LdapRecord(entry.DistinguishedName, attributes));
			}
		}

		return new LdapReply((int)response.ResultCode, response.ErrorMessage ?? string.Empty, records);
	}
}
