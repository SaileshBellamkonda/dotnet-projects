// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Concurrent;
using System.Diagnostics;
using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.Sap.GuiScripting.Testing;

/// <summary>
/// Tests of the asynchronous wrapper, the single sign-on logon and the spans of the library.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class SapGuiMockAsyncAndTracingTests
{
	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	/// <summary>
	/// Verifies that the registered connector logs on and drives the session, and that disposing releases it without logging off.
	/// </summary>
	[Fact]
	public async Task AsyncConnector_LogsOnAndDrivesTheSession()
	{
		// Arrange
		using SapGuiMock sap = new();
		sap.AddUser("JSMITH", "secret-1");
		sap.Transaction("MM03").TextField("usr/ctxtMATNR");
		await using ServiceProvider provider = new ServiceCollection().AddSapGuiScripting().AddSapGuiMock(sap).BuildServiceProvider();
		ISapGuiAsyncConnector connector = provider.GetRequiredService<ISapGuiAsyncConnector>();

		// Act
		SapGuiAsyncLogonResult result = await connector.LogonAsync("PRD", new SapGuiLogonRequest { Client = "100", User = "JSMITH", Password = "secret-1" }, Ct);
		ISapGuiAsyncSession session = result.EnsureLoggedOn();
		await session.StartTransactionAsync("MM03", Ct);
		await session.SetTextAsync("wnd[0]/usr/ctxtMATNR", "4711", Ct);
		await session.PressEnterAsync(Ct);
		string text = await session.GetTextAsync("wnd[0]/usr/ctxtMATNR", Ct);
		SapGuiSessionInfo info = await session.GetInfoAsync(Ct);
		await session.DisposeAsync();

		// Assert
		Assert.Equal("4711", text);
		Assert.Equal("MM03", info.Transaction);
		await Assert.ThrowsAsync<ObjectDisposedException>(() => session.GetInfoAsync(Ct));
		ISapGuiAsyncSession? attached = await connector.AttachAsync(cancellationToken: Ct);
		Assert.NotNull(attached);
		await attached.LogoffAsync(Ct);
		await attached.DisposeAsync();
		Assert.Null(await connector.AttachAsync(cancellationToken: Ct));
	}

	/// <summary>
	/// Verifies that a refused asynchronous logon returns no session.
	/// </summary>
	[Fact]
	public async Task AsyncConnector_ReportsARefusedLogon()
	{
		// Arrange
		using SapGuiMock sap = new();
		sap.AddUser("JSMITH", "secret-1");
		await using ServiceProvider provider = new ServiceCollection().AddSapGuiScripting().AddSapGuiMock(sap).BuildServiceProvider();
		ISapGuiAsyncConnector connector = provider.GetRequiredService<ISapGuiAsyncConnector>();

		// Act
		SapGuiAsyncLogonResult result = await connector.LogonByConnectionStringAsync("/H/host/S/3200", new SapGuiLogonRequest { Client = "100", User = "JSMITH", Password = "no" }, Ct);

		// Assert
		Assert.Equal(SapGuiLogonStatus.InvalidLogon, result.Status);
		Assert.Null(result.Session);
		Assert.Throws<SapGuiLogonException>(() => result.EnsureLoggedOn());
	}

	/// <summary>
	/// Verifies that single sign-on logs on without a logon screen, and says so when SAP asks for credentials instead.
	/// </summary>
	/// <param name="scenario">The state that is set up.</param>
	/// <param name="expected">The status that the library reports.</param>
	[Theory]
	[InlineData("signed-on", SapGuiLogonStatus.LoggedOn)]
	[InlineData("not-set-up", SapGuiLogonStatus.SingleSignOnNotPerformed)]
	[InlineData("locked", SapGuiLogonStatus.SingleSignOnNotPerformed)]
	[InlineData("elsewhere", SapGuiLogonStatus.AlreadyLoggedOn)]
	public void SingleSignOn_ReportsTheStatusOfTheScenario(string scenario, SapGuiLogonStatus expected)
	{
		// Arrange
		using SapGuiMock sap = new();
		SapGuiMockUser user = sap.AddUser("JSMITH", "secret-1");
		user.IsLocked = scenario == "locked";
		user.IsLoggedOnElsewhere = scenario == "elsewhere";
		sap.SingleSignOnUser = scenario == "not-set-up" ? null : "JSMITH";
		using ISapGuiApplication application = sap.Connector.Connect();

		// Act
		SapGuiLogonResult result = application.LogonWithSingleSignOn("PRD");

		// Assert
		Assert.Equal(expected, result.Status);
		Assert.Equal(result.Succeeded ? 1 : 0, application.Connections.Count);
		Assert.Equal(result.Succeeded ? "JSMITH" : null, result.Session?.Info.User);
	}

	/// <summary>
	/// Verifies that connecting, logon and transactions produce spans in the trace of the caller, without names of users.
	/// </summary>
	[Fact]
	public async Task Spans_BelongToTheTraceOfTheCallerAndNameNoUser()
	{
		// Arrange
		ConcurrentQueue<Activity> spans = new();
		using ActivityListener listener = new()
		{
			ShouldListenTo = static source => source.Name == SapGuiDiagnostics.ActivitySourceName,
			Sample = static (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllDataAndRecorded,
			ActivityStopped = spans.Enqueue,
		};
		ActivitySource.AddActivityListener(listener);

		using SapGuiMock sap = new();
		sap.AddUser("JSMITH", "secret-1");
		sap.Transaction("MM03");
		await using ServiceProvider provider = new ServiceCollection().AddSapGuiScripting().AddSapGuiMock(sap).BuildServiceProvider();
		ISapGuiAsyncConnector connector = provider.GetRequiredService<ISapGuiAsyncConnector>();
		using Activity caller = new("caller");
		caller.Start();

		// Act
		SapGuiAsyncLogonResult result = await connector.LogonAsync("PRD", new SapGuiLogonRequest { Client = "100", User = "JSMITH", Password = "secret-1" }, Ct);
		await using ISapGuiAsyncSession session = result.EnsureLoggedOn();
		await session.StartTransactionAsync("mm03", Ct);
		await session.SendCommandAsync("/nZZZZ secret-argument", Ct);

		// Assert
		List<Activity> own = [.. spans.Where(span => span.TraceId == caller.TraceId)];
		Assert.Equal(["sap.gui.connect", "sap.gui.logon", "sap.gui.transaction", "sap.gui.command"], own.Select(static span => span.OperationName));
		Assert.Equal("LoggedOn", own[1].GetTagItem("sap.logon.status"));
		Assert.Equal("MM03", own[2].GetTagItem("sap.transaction"));
		Assert.Equal("TST", own[2].GetTagItem("sap.system"));
		Assert.Equal("ZZZZ", own[3].GetTagItem("sap.transaction"));
		Assert.DoesNotContain(own.SelectMany(static span => span.TagObjects), static tag => $"{tag.Value}".Contains("JSMITH", StringComparison.OrdinalIgnoreCase)
			|| $"{tag.Value}".Contains("secret", StringComparison.Ordinal));
	}
}
