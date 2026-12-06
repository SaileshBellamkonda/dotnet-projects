// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.AspNetCore.Builder;

namespace GoldBull.Web.WorkflowDemo;

/// <summary>The settings of the screens' app, which no container engine is needed for.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class DemoUiConfigurationTests
{
	[Fact]
	public async Task BuildUiApp_CallsTheApiAppAndSignsInAsTheDeveloper_WhateverTheSharedSettingsSay()
	{
		Uri api = new("http://127.0.0.1:5999/");

		WebApplication ui = Program.BuildUiApp(
			DemoFixture.Arguments("--WorkflowApi:BaseAddress=http://elsewhere.invalid", "--Authentication:Mode=Oidc", "--Ui:RenderMode=WebAssembly"),
			api);

		await using (ui.ConfigureAwait(true))
		{
			Assert.Equal(api.AbsoluteUri, ui.Configuration["WorkflowApi:BaseAddress"]);
			Assert.Equal("Development", ui.Configuration["Authentication:Mode"]);
			Assert.Equal("Server", ui.Configuration["Ui:RenderMode"]);
		}
	}

	[Fact]
	public void BuildUiApp_OutsideDevelopment_Refuses()
		=> Assert.Throws<DemoStartupException>(() => Program.BuildUiApp(["--environment=Production"], new Uri("http://127.0.0.1:5999/")));
}
