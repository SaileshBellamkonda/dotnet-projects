// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Sap.GuiScripting.Internal;

/// <summary>
/// The <see cref="ISapGuiConnector"/> that attaches to the running SAP Logon through the Running Object Table.
/// </summary>
/// <remarks>
/// <para>
/// The connector never runs against an unvalidated release: it reads <c>GuiApplication.MajorVersion</c>, maps it to a <see cref="SapGuiVersion"/>, and raises an
/// <see cref="UnsupportedSapGuiVersionException"/> outside <see cref="SapGuiScriptingOptions.SupportedVersions"/>. A failure surfaces on <see cref="Connect"/>, never at
/// registration.
/// </para>
/// </remarks>
internal sealed class SapGuiScriptingConnector : ISapGuiConnector
{
	private const string ROT_DISPLAY_NAME = "SAPGUI";
	private const int VERSION_MAJOR_DIVISOR = 1000;
	private const int VERSION_MINOR_DIVISOR = 10;

	private readonly IComDispatcher _dispatcher;
	private readonly ISapGuiRotAccessor _rotAccessor;
	private readonly SapGuiScriptingOptions _options;
	private readonly TimeProvider _timeProvider;
	private readonly ILogger _logger;

	/// <summary>
	/// Initializes a new instance of the <see cref="SapGuiScriptingConnector"/> class.
	/// </summary>
	/// <param name="dispatcher">The late-bound COM dispatcher.</param>
	/// <param name="rotAccessor">The Running Object Table accessor.</param>
	/// <param name="options">The connector options.</param>
	/// <param name="timeProvider">The clock for waits, or <see langword="null"/> for <see cref="TimeProvider.System"/>.</param>
	/// <param name="loggerFactory">The logger factory, or <see langword="null"/> for no logging.</param>
	internal SapGuiScriptingConnector(
		IComDispatcher dispatcher,
		ISapGuiRotAccessor rotAccessor,
		IOptions<SapGuiScriptingOptions> options,
		TimeProvider? timeProvider = null,
		ILoggerFactory? loggerFactory = null)
	{
		ArgumentNullException.ThrowIfNull(dispatcher);
		ArgumentNullException.ThrowIfNull(rotAccessor);
		ArgumentNullException.ThrowIfNull(options);

		_dispatcher = dispatcher;
		_rotAccessor = rotAccessor;
		_options = options.Value;
		_timeProvider = timeProvider ?? TimeProvider.System;
		_logger = (loggerFactory ?? NullLoggerFactory.Instance).CreateLogger<SapGuiScriptingConnector>();
	}

	/// <inheritdoc />
	public SapGuiVersionRange SupportedVersions => _options.SupportedVersions;

	/// <inheritdoc />
	public ISapGuiApplication Connect()
	{
		using Activity? activity = SapGuiTracing.Source.StartActivity(SapGuiTracing.CONNECT, ActivityKind.Client);
		try
		{
			long start = _timeProvider.GetTimestamp();
			while (true)
			{
				try
				{
					SapGuiApplication application = Attach();
					activity?.SetTag(SapGuiTracing.VERSION_TAG, application.Version.ToString());
					return application;
				}
				catch (SapGuiScriptingUnavailableException) when (_timeProvider.GetElapsedTime(start) < _options.ConnectTimeout)
				{
					_timeProvider.Sleep(_options.PollInterval);
				}
			}
		}
		catch (Exception ex) when (SapGuiTracing.Fail(activity, ex))
		{
			throw;
		}
	}

	private SapGuiApplication Attach()
	{
		object rotObject = _rotAccessor.TryGetObject(ROT_DISPLAY_NAME)
			?? throw new SapGuiScriptingUnavailableException("SAP GUI is not running, scripting is disabled in SAP GUI, or the process is not in the interactive user's logon session.");

		object? engine;
		try
		{
			engine = _dispatcher.Invoke(rotObject, SapGuiMembers.GET_SCRIPTING_ENGINE);
		}
		catch (SapGuiException ex)
		{
			throw new SapGuiScriptingUnavailableException("SAP GUI did not provide a scripting engine; scripting may be disabled in the SAP GUI options.", ex);
		}
		finally
		{
			_dispatcher.Release(rotObject);
		}

		if (engine is null)
		{
			throw new SapGuiScriptingUnavailableException("SAP GUI did not provide a scripting engine; scripting may be disabled in the SAP GUI options.");
		}

		try
		{
			SapGuiVersion version = MapVersion(_dispatcher.GetInt32(engine, SapGuiMembers.MAJOR_VERSION));
			if (!SupportedVersions.Contains(version))
			{
				throw new UnsupportedSapGuiVersionException($"SAP GUI {version} is not supported; the supported releases are {SupportedVersions}.")
				{
					Version = version,
					SupportedVersions = SupportedVersions,
				};
			}

			SapGuiContext context = new(_dispatcher, _options, _timeProvider, _logger);
			return new SapGuiApplication(context, engine, version);
		}
		catch
		{
			_dispatcher.Release(engine);
			throw;
		}
	}

	/// <summary>
	/// Maps the <c>MajorVersion</c> that SAP GUI reports to a release.
	/// </summary>
	/// <param name="majorVersion">The reported value, which encodes the release as <c>MMmm0</c>, for example 8000 for 8.00 and 8100 for 8.10.</param>
	/// <returns>The release.</returns>
	internal static SapGuiVersion MapVersion(int majorVersion) => new(majorVersion / VERSION_MAJOR_DIVISOR, majorVersion % VERSION_MAJOR_DIVISOR / VERSION_MINOR_DIVISOR);
}
