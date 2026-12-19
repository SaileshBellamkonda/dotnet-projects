// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Sap.GuiScripting.Internal;

/// <summary>
/// The <see cref="ISapGuiAsyncConnector"/> over the connector and the STA dispatcher. Each session gets its own application, which it releases when it is disposed.
/// </summary>
internal sealed class SapGuiAsyncConnector(ISapGuiConnector connector, ISapGuiStaDispatcher dispatcher) : ISapGuiAsyncConnector
{
	/// <inheritdoc />
	public Task<ISapGuiAsyncSession?> AttachAsync(Func<SapGuiSessionInfo, bool>? predicate = null, CancellationToken cancellationToken = default) =>
		dispatcher.InvokeAsync<ISapGuiAsyncSession?>(
			() =>
			{
				ISapGuiApplication application = connector.Connect();
				bool kept = false;
				try
				{
					ISapGuiSession? session = predicate is null ? application.ActiveSession : application.FindSession(predicate);
					if (session is null)
					{
						return null;
					}

					kept = true;
					return new SapGuiAsyncSession(dispatcher, application, session);
				}
				finally
				{
					if (!kept)
					{
						application.Dispose();
					}
				}
			},
			cancellationToken);

	/// <inheritdoc />
	public Task<SapGuiAsyncLogonResult> LogonAsync(string logonEntry, SapGuiLogonRequest request, CancellationToken cancellationToken = default)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(logonEntry);
		ArgumentNullException.ThrowIfNull(request);
		return Run(application => application.Logon(logonEntry, request), cancellationToken);
	}

	/// <inheritdoc />
	public Task<SapGuiAsyncLogonResult> LogonByConnectionStringAsync(string connectionString, SapGuiLogonRequest request, CancellationToken cancellationToken = default)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(connectionString);
		ArgumentNullException.ThrowIfNull(request);
		return Run(application => application.LogonByConnectionString(connectionString, request), cancellationToken);
	}

	/// <inheritdoc />
	public Task<SapGuiAsyncLogonResult> LogonWithSingleSignOnAsync(string logonEntry, SapGuiMultipleLogonAction multipleLogon = SapGuiMultipleLogonAction.Fail, CancellationToken cancellationToken = default)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(logonEntry);
		return Run(application => application.LogonWithSingleSignOn(logonEntry, multipleLogon), cancellationToken);
	}

	/// <inheritdoc />
	public Task<SapGuiAsyncLogonResult> LogonWithSingleSignOnByConnectionStringAsync(string connectionString, SapGuiMultipleLogonAction multipleLogon = SapGuiMultipleLogonAction.Fail, CancellationToken cancellationToken = default)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(connectionString);
		return Run(application => application.LogonWithSingleSignOnByConnectionString(connectionString, multipleLogon), cancellationToken);
	}

	private Task<SapGuiAsyncLogonResult> Run(Func<ISapGuiApplication, SapGuiLogonResult> logon, CancellationToken cancellationToken) =>
		dispatcher.InvokeAsync(
			() =>
			{
				ISapGuiApplication application = connector.Connect();
				bool kept = false;
				try
				{
					SapGuiLogonResult result = logon(application);
					kept = result.Succeeded;
					return new SapGuiAsyncLogonResult
					{
						Status = result.Status,
						Message = result.Message,
						StatusMessage = result.StatusMessage,
						PasswordChanged = result.PasswordChanged,
						ScreenCapture = result.ScreenCapture,
						Session = result.Succeeded ? new SapGuiAsyncSession(dispatcher, application, result.Session) : null,
					};
				}
				finally
				{
					if (!kept)
					{
						application.Dispose();
					}
				}
			},
			cancellationToken);
}
