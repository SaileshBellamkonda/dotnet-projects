// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Sap.GuiScripting.Internal;

/// <summary>
/// The late-bound <see cref="IComDispatcher"/>: calls COM members with <c>Type.InvokeMember</c>.
/// </summary>
/// <remarks>
/// <para>
/// A call that SAP GUI rejects as busy (<c>RPC_E_CALL_REJECTED</c>, <c>RPC_E_SERVERCALL_RETRYLATER</c>) is retried up to
/// <see cref="SapGuiScriptingOptions.CallRejectedRetryCount"/> times, <see cref="SapGuiScriptingOptions.PollInterval"/> apart; no <c>IMessageFilter</c> is registered, because
/// a multithreaded apartment cannot register one. Every other COM failure is raised as a <see cref="SapGuiException"/> that carries the member name and the original
/// exception.
/// </para>
/// <para>
/// Arguments and results are never logged; Debug logs carry only the member name.
/// </para>
/// </remarks>
internal sealed class ComDispatcher : IComDispatcher
{
	private readonly SapGuiScriptingOptions _options;
	private readonly TimeProvider _timeProvider;
	private readonly ILogger _logger;

	/// <summary>
	/// Initializes a new instance of the <see cref="ComDispatcher"/> class.
	/// </summary>
	/// <param name="options">The options that bound the retries.</param>
	/// <param name="timeProvider">The clock that paces the retries.</param>
	/// <param name="logger">The logger.</param>
	internal ComDispatcher(IOptions<SapGuiScriptingOptions> options, TimeProvider timeProvider, ILogger<ComDispatcher> logger)
	{
		ArgumentNullException.ThrowIfNull(options);
		ArgumentNullException.ThrowIfNull(timeProvider);
		ArgumentNullException.ThrowIfNull(logger);

		_options = options.Value;
		_timeProvider = timeProvider;
		_logger = logger;
	}

	/// <inheritdoc />
	public object? GetProperty(object target, string member, params object?[] args) => Dispatch(target, member, BindingFlags.GetProperty, args);

	/// <inheritdoc />
	public void SetProperty(object target, string member, object? value) => Dispatch(target, member, BindingFlags.SetProperty, [value]);

	/// <inheritdoc />
	public object? Invoke(object target, string member, params object?[] args) => Dispatch(target, member, BindingFlags.InvokeMethod, args);

	/// <inheritdoc />
	public void Release(object? comObject)
	{
		if (comObject is not null && Marshal.IsComObject(comObject))
		{
			Marshal.ReleaseComObject(comObject);
		}
	}

	private object? Dispatch(object target, string member, BindingFlags flags, object?[] args)
	{
		ArgumentNullException.ThrowIfNull(target);
		ArgumentException.ThrowIfNullOrWhiteSpace(member);
		ArgumentNullException.ThrowIfNull(args);

		int maxRetries = _options.CallRejectedRetryCount;
		for (int attempt = 0; ; attempt++)
		{
			try
			{
				SapGuiLog.Call(_logger, member);
				return target.GetType().InvokeMember(member, flags, null, target, args, CultureInfo.InvariantCulture);
			}
			// A COM call surfaces some HRESULTs unwrapped as other .NET types, for example E_NOTIMPL from a stale component as NotImplementedException.
			catch (Exception ex) when (ex is TargetInvocationException or COMException or InvalidComObjectException or MissingMemberException
				or NotImplementedException or ArgumentException or InvalidCastException or UnauthorizedAccessException or TargetParameterCountException)
			{
				Exception cause = ex is TargetInvocationException { InnerException: { } inner } ? inner : ex;
				if (cause is COMException com && ComHResults.IsCallRejected(com.HResult) && attempt < maxRetries)
				{
					SapGuiLog.CallRejected(_logger, member, attempt + 1, maxRetries);
					_timeProvider.Sleep(_options.PollInterval);
					continue;
				}

				throw Translate(member, cause);
			}
		}
	}

	private static SapGuiException Translate(string member, Exception cause) => cause switch
	{
		COMException { HResult: ComHResults.SAP_SCRIPTING_DISABLED_BY_SERVER } com => new SapGuiScriptingUnavailableException(
			"SAP GUI scripting is disabled by the SAP server (error 624).", com)
		{ MemberName = member },
		COMException { HResult: ComHResults.DISP_E_UNKNOWNNAME } or MissingMemberException => new SapGuiException($"SAP GUI call '{member}' failed: this SAP GUI release has no such member.", cause) { MemberName = member },
		COMException com => new SapGuiException(
			string.Create(CultureInfo.InvariantCulture, $"SAP GUI call '{member}' failed (HRESULT 0x{com.HResult:X8}): {com.Message}"), com)
		{ MemberName = member },
		InvalidComObjectException => new SapGuiException($"SAP GUI call '{member}' failed: the component is no longer valid.", cause) { MemberName = member },
		_ => new SapGuiException($"SAP GUI call '{member}' failed: {cause.Message}", cause) { MemberName = member },
	};
}
