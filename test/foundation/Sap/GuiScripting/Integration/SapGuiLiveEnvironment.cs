// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Sap.GuiScripting.Integration;

/// <summary>
/// A live attach to the running SAP Logon for the integration tests, or <see langword="null"/> when SAP GUI is not reachable.
/// </summary>
/// <remarks>
/// <para>
/// The integration tests skip, not fail, when this returns <see langword="null"/>, so they are safe on a machine without SAP GUI.
/// </para>
/// </remarks>
[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The provider and the application are owned by the returned object.")]
internal sealed class SapGuiLiveEnvironment : IDisposable
{
	private readonly ServiceProvider _provider;

	private SapGuiLiveEnvironment(ServiceProvider provider, ISapGuiApplication application)
	{
		_provider = provider;
		Application = application;
	}

	/// <summary>Gets the attached application.</summary>
	internal ISapGuiApplication Application { get; }

	/// <summary>
	/// Attaches to the running SAP Logon.
	/// </summary>
	/// <param name="configure">Adjusts the options, or <see langword="null"/> for the defaults.</param>
	/// <returns>The environment, or <see langword="null"/> when SAP GUI is not running or scripting is disabled.</returns>
	internal static SapGuiLiveEnvironment? TryAttach(Action<SapGuiScriptingOptions>? configure = null)
	{
		ServiceCollection services = new();
		services.AddSapGuiScripting(configure);
		ServiceProvider provider = services.BuildServiceProvider();
		try
		{
			return new SapGuiLiveEnvironment(provider, provider.GetRequiredService<ISapGuiConnector>().Connect());
		}
		catch (SapGuiScriptingUnavailableException)
		{
			provider.Dispose();
			return null;
		}
		catch
		{
			provider.Dispose();
			throw;
		}
	}

	/// <summary>
	/// Finds a session that is logged on to an SAP system.
	/// </summary>
	/// <returns>The session, or <see langword="null"/> when no session is logged on.</returns>
	internal ISapGuiSession? FindLoggedOnSession() => Application.FindSession(static info => info.User.Length > 0);

	/// <inheritdoc />
	public void Dispose()
	{
		Application.Dispose();
		_provider.Dispose();
	}
}
