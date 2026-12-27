// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Server.Separation.Protocol;

/// <summary>Where a connection stands, as the monitor sees it.</summary>
internal enum SshMonitorState
{
	AwaitingHello,
	BeforeLogin,
	LoggedIn,
	Closing,
}

/// <summary>Why a request is not taken.</summary>
internal enum SshMonitorViolation
{
	None,
	Malformed,
	OutOfState,
	OverRate,
	ChannelFailed,

	// Not a violation: what arrives after the monitor gave the connection up is dropped.
	Abandoned,
}

/// <summary>Judges every request of the network process of one connection by the state and the rate of its kind.</summary>
/// <remarks>
/// <para>
/// A request never moves the connection forward by itself. That a key exchange is complete, that an authentication request
/// is answered and that the client is logged in only the monitor says. One authentication request is outstanding at a
/// time, and an answer or a token of a conversation is taken only when the monitor waits for one. After a refused request
/// nothing is taken. No method the monitor calls throws because of what the network process sent.
/// </para>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
/// <param name="time">The clock of the rate limits.</param>
internal sealed class SshMonitorStateMachine(TimeProvider time)
{
	private readonly Lock _gate = new();
	private readonly SshMonitorRates _rates = new(time);
	private SshMonitorState _state;
	private Authentication _authentication;
	private SshMonitorMessageType _method;
	private string? _userName;
	private bool _exchanging;
	private bool _keyed;
	private bool _greeted;
	private bool _loggedIn;
	private bool _ended;
	private bool _abandoned;

	// Where the outstanding authentication request is.
	private enum Authentication
	{
		Idle,
		Verifying,
		AwaitingClient,
	}

	/// <summary>Gets where the connection stands.</summary>
	public SshMonitorState State
	{
		get
		{
			lock (_gate)
			{
				return _state;
			}
		}
	}

	/// <summary>Gets the name of the user authentication is for, or <see langword="null"/> before one is named.</summary>
	public string? UserName
	{
		get
		{
			lock (_gate)
			{
				return _userName;
			}
		}
	}

	/// <summary>Gets whether the monitor gave the connection up; what arrives then was sent without knowing it.</summary>
	public bool IsAbandoned
	{
		get
		{
			lock (_gate)
			{
				return _abandoned;
			}
		}
	}

	/// <summary>Gives the connection up from the monitor's side; what arrives from then on is dropped, not judged.</summary>
	public void Abandon()
	{
		lock (_gate)
		{
			_abandoned = true;
			_state = SshMonitorState.Closing;
		}
	}

	/// <summary>Judges one request and takes what it changes.</summary>
	/// <param name="request">The request.</param>
	/// <returns><see cref="SshMonitorViolation.None"/> when the request is taken.</returns>
	public SshMonitorViolation Admit(SshMonitorMessage request)
	{
		ArgumentNullException.ThrowIfNull(request);
		SshMonitorMessageType type = request.Type;

		lock (_gate)
		{
			if (_abandoned)
			{
				return SshMonitorViolation.Abandoned;
			}

			SshMonitorViolation violation = _ended || !InState(request) ? SshMonitorViolation.OutOfState
				: !_rates.TryTake(type) ? SshMonitorViolation.OverRate
				: SshMonitorViolation.None;

			if (violation != SshMonitorViolation.None)
			{
				_ended = true;
				_state = SshMonitorState.Closing;

				return violation;
			}

			switch (type)
			{
				case SshMonitorMessageType.Hello:
					_greeted = true;
					_state = SshMonitorState.BeforeLogin;
					break;
				case SshMonitorMessageType.KexStart:
					_exchanging = true;
					break;
				case SshMonitorMessageType.AuthBegin:
					_userName = ((SshMonitorAuthBegin)request).UserName;
					_authentication = Authentication.Idle;
					break;
				case SshMonitorMessageType.AuthKeyQuery:
				case SshMonitorMessageType.AuthPublicKey:
				case SshMonitorMessageType.AuthHostBased:
				case SshMonitorMessageType.AuthPassword:
				case SshMonitorMessageType.AuthInteractive:
				case SshMonitorMessageType.AuthGss:
				case SshMonitorMessageType.AuthCustom:
					_method = type;
					_authentication = Authentication.Verifying;
					break;
				case SshMonitorMessageType.AuthInteractiveAnswer:
					_authentication = Authentication.Verifying;
					break;
				case SshMonitorMessageType.TransportLost:
					_state = SshMonitorState.Closing;
					break;
				case SshMonitorMessageType.Disconnect:
					// A network process that leaves before it greeted has nothing more to say.
					_ended = !_greeted;
					_state = SshMonitorState.Closing;
					break;
				default:
					break;
			}

			return SshMonitorViolation.None;
		}
	}

	/// <summary>Records that the running key exchange is complete.</summary>
	/// <exception cref="InvalidOperationException">Thrown when none runs; no request can bring that about.</exception>
	public void CompleteKeyExchange()
	{
		lock (_gate)
		{
			if (!_exchanging)
			{
				throw new InvalidOperationException("No key exchange runs.");
			}

			_exchanging = false;
			_keyed = true;
		}
	}

	/// <summary>Records that the outstanding authentication request was answered without a login.</summary>
	public void CompleteRequest() => Move(Authentication.Idle);

	/// <summary>Records that a prompt or a token went to the client and its answer is waited for.</summary>
	public void AwaitClient() => Move(Authentication.AwaitingClient);

	/// <summary>Logs the client in, as the result of the outstanding authentication request.</summary>
	/// <param name="userName">The name that was verified.</param>
	/// <returns>
	/// <see langword="false"/> when the connection is closing, no request is being verified or the name is not the one the
	/// request was made for; the client is then not to be told of a success. A key exchange the client started meanwhile
	/// does not stand in the way.
	/// </returns>
	public bool CompleteLogin(string userName)
	{
		ArgumentNullException.ThrowIfNull(userName);

		lock (_gate)
		{
			if (_state != SshMonitorState.BeforeLogin || _authentication != Authentication.Verifying
				|| !string.Equals(userName, _userName, StringComparison.Ordinal))
			{
				return false;
			}

			_authentication = Authentication.Idle;
			_loggedIn = true;
			_state = SshMonitorState.LoggedIn;

			return true;
		}
	}

	/// <summary>Takes no further request but those that end things.</summary>
	public void Close()
	{
		lock (_gate)
		{
			_state = SshMonitorState.Closing;
		}
	}

	/// <summary>Takes no further request at all.</summary>
	public void End()
	{
		lock (_gate)
		{
			_ended = true;
			_state = SshMonitorState.Closing;
		}
	}

	private void Move(Authentication next)
	{
		lock (_gate)
		{
			if (_authentication == Authentication.Verifying)
			{
				_authentication = next;
			}
		}
	}

	// A type that is not a request is out of every state.
	private bool InState(SshMonitorMessage request)
	{
		bool before = _state == SshMonitorState.BeforeLogin;
		bool after = _state == SshMonitorState.LoggedIn;

		return request.Type switch
		{
			SshMonitorMessageType.Hello => _state == SshMonitorState.AwaitingHello,
			SshMonitorMessageType.KexInit or SshMonitorMessageType.KexStart => (before || after) && !_exchanging,
			SshMonitorMessageType.KexMessage => (before || after) && _exchanging,
			// The name cannot change while a request for it is being verified.
			SshMonitorMessageType.AuthBegin => before && _keyed && !_exchanging && _authentication != Authentication.Verifying,
			SshMonitorMessageType.AuthKeyQuery or SshMonitorMessageType.AuthPublicKey or SshMonitorMessageType.AuthHostBased
				or SshMonitorMessageType.AuthPassword or SshMonitorMessageType.AuthInteractive
				or SshMonitorMessageType.AuthInteractiveAnswer or SshMonitorMessageType.AuthGss
				or SshMonitorMessageType.AuthCustom => before && _keyed && !_exchanging && _userName is not null && InConversation(request),
			SshMonitorMessageType.OpenSession or SshMonitorMessageType.OpenConnect or SshMonitorMessageType.Listen
				or SshMonitorMessageType.CancelListen or SshMonitorMessageType.SessionRequest or SshMonitorMessageType.Sftp
				or SshMonitorMessageType.AgentForward or SshMonitorMessageType.X11Forward or SshMonitorMessageType.Data
				or SshMonitorMessageType.Credit or SshMonitorMessageType.ResumableOpen or SshMonitorMessageType.Attach
				or SshMonitorMessageType.TransportLost or SshMonitorMessageType.Service
				or SshMonitorMessageType.HostKeyProof
					or SshMonitorMessageType.Authorize => after,
			// Streams exist only after a login, so only then is there one to close.
			// The answer to a request of the server, and what was measured, may cross its end.
			SshMonitorMessageType.Close or SshMonitorMessageType.GlobalReply or SshMonitorMessageType.Span =>
				after || (_loggedIn && _state == SshMonitorState.Closing),
			SshMonitorMessageType.Report => _greeted,
			SshMonitorMessageType.Disconnect => true,
			_ => false,
		};
	}

	// A new request abandons a conversation that waits for the client; a continuation needs one of its own method.
	private bool InConversation(SshMonitorMessage request)
	{
		SshMonitorMessageType? continued = request switch
		{
			SshMonitorAuthInteractiveAnswer => SshMonitorMessageType.AuthInteractive,
			SshMonitorAuthGss { Step: not SshMonitorGssStep.Start } => SshMonitorMessageType.AuthGss,
			SshMonitorAuthCustom { Number: not 0 } => SshMonitorMessageType.AuthCustom,
			_ => null,
		};

		return continued is null
			? _authentication != Authentication.Verifying
			: _authentication == Authentication.AwaitingClient && _method == continued;
	}
}
