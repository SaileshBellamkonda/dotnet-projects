// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Sap.GuiScripting.Internal;

internal sealed partial class SapGuiSession : SapGuiComObject, ISapGuiSession
{
	// The ABAP program behind SAP's system message popups.
	private const string SYSTEM_MESSAGE_PROGRAM = "SAPMSDYP";

	/// <inheritdoc />
	public void StartTransaction(string transactionCode)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(transactionCode);
		ThrowIfDisposed();

		string code = NormalizeTransactionCode(transactionCode);
		SapGuiLog.TransactionStarted(Context.Logger, code);
		using Activity? activity = StartActivity(SapGuiTracing.TRANSACTION);
		activity?.SetTag(SapGuiTracing.TRANSACTION_TAG, code.ToUpperInvariant());
		try
		{
			Dispatcher.Invoke(ComObject, SapGuiMembers.START_TRANSACTION, code);
			WaitReady();
			ThrowIfSystemMessage();
		}
		catch (Exception ex) when (SapGuiTracing.Fail(activity, ex))
		{
			throw;
		}
	}

	/// <inheritdoc />
	public void EndTransaction()
	{
		ThrowIfDisposed();
		SapGuiLog.TransactionEnded(Context.Logger);
		using Activity? activity = StartActivity(SapGuiTracing.END_TRANSACTION);
		try
		{
			Dispatcher.Invoke(ComObject, SapGuiMembers.END_TRANSACTION);
			WaitReady();
		}
		catch (Exception ex) when (SapGuiTracing.Fail(activity, ex))
		{
			throw;
		}
	}

	/// <inheritdoc />
	public void SendCommand(string command)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(command);
		ThrowIfDisposed();

		SapGuiLog.CommandSent(Context.Logger);
		using Activity? activity = StartActivity(SapGuiTracing.COMMAND);
		if (activity is not null && SapGuiTracing.TransactionOf(command) is { } code)
		{
			activity.SetTag(SapGuiTracing.TRANSACTION_TAG, code);
		}

		try
		{
			Dispatcher.Invoke(ComObject, SapGuiMembers.SEND_COMMAND, command);
			WaitReady();
			ThrowIfSystemMessage();
		}
		catch (Exception ex) when (SapGuiTracing.Fail(activity, ex))
		{
			throw;
		}
	}

	/// <inheritdoc />
	public void SendVKey(SapGuiVKey key)
	{
		ThrowIfDisposed();

		object window = Context.Dispatcher.GetProperty(ComObject, SapGuiMembers.ACTIVE_WINDOW) ?? throw new SapGuiException("The session has no active window.") { MemberName = SapGuiMembers.ACTIVE_WINDOW };
		try
		{
			SapGuiWindow.SendKey(this, window, key);
		}
		finally
		{
			Context.Dispatcher.Release(window);
		}
	}

	/// <inheritdoc />
	public void PressEnter() => SendVKey(SapGuiVKey.Enter);

	/// <inheritdoc />
	public void PressBack() => SendVKey(SapGuiVKey.F3);

	/// <inheritdoc />
	public void PressExecute() => SendVKey(SapGuiVKey.F8);

	/// <inheritdoc />
	public void PressSave() => SendVKey(SapGuiVKey.CtrlS);

	/// <inheritdoc />
	public void PressCancel() => SendVKey(SapGuiVKey.F12);

	/// <inheritdoc />
	public bool CanExecute(SapGuiCommand command)
	{
		SapGuiVKey key = ToVKey(command);
		ThrowIfDisposed();

		object window = Context.Dispatcher.GetProperty(ComObject, SapGuiMembers.ACTIVE_WINDOW) ?? throw new SapGuiException("The session has no active window.") { MemberName = SapGuiMembers.ACTIVE_WINDOW };
		try
		{
			return SapGuiWindow.IsKeyAllowed(Context.Dispatcher, window, key);
		}
		finally
		{
			Context.Dispatcher.Release(window);
		}
	}

	/// <inheritdoc />
	public void Execute(SapGuiCommand command) => SendVKey(ToVKey(command));

	/// <summary>
	/// Removes a leading <c>/n</c> or <c>/N</c> from a transaction code.
	/// </summary>
	/// <param name="transactionCode">The code as the caller wrote it.</param>
	/// <returns>The bare transaction code.</returns>
	/// <exception cref="ArgumentException">The code is empty after the prefix is removed.</exception>
	internal static string NormalizeTransactionCode(string transactionCode)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(transactionCode);

		string code = transactionCode.Trim();
		if (code.StartsWith("/n", StringComparison.OrdinalIgnoreCase))
		{
			code = code[2..].Trim();
		}

		ArgumentException.ThrowIfNullOrEmpty(code, nameof(transactionCode));
		return code;
	}

	private void ThrowIfSystemMessage()
	{
		ISapGuiPopup? popup = GetPopup();
		if (popup is null || !string.Equals(Info.Program, SYSTEM_MESSAGE_PROGRAM, StringComparison.OrdinalIgnoreCase))
		{
			return;
		}

		string title = popup.Title;
		string text = popup.Message;
		throw Failed(new SapGuiPopupException($"SAP answered with a message popup: {text}")
		{
			Title = title,
			PopupMessage = text,
		});
	}

	private static SapGuiVKey ToVKey(SapGuiCommand command) => command switch
	{
		SapGuiCommand.Save => SapGuiVKey.CtrlS,
		SapGuiCommand.Back => SapGuiVKey.F3,
		SapGuiCommand.Exit => SapGuiVKey.ShiftF3,
		SapGuiCommand.Cancel => SapGuiVKey.F12,
		SapGuiCommand.Print => SapGuiVKey.CtrlP,
		SapGuiCommand.Find => SapGuiVKey.CtrlF,
		SapGuiCommand.FindNext => SapGuiVKey.CtrlG,
		SapGuiCommand.FirstPage => SapGuiVKey.CtrlPageUp,
		SapGuiCommand.PreviousPage => SapGuiVKey.PageUp,
		SapGuiCommand.NextPage => SapGuiVKey.PageDown,
		SapGuiCommand.LastPage => SapGuiVKey.CtrlPageDown,
		_ => throw new ArgumentOutOfRangeException(nameof(command), command, "The command is not defined."),
	};
}
