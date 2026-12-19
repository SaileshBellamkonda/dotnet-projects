// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json;

namespace GoldBull.Sap.GuiScripting.Testing;

/// <summary>
/// Tests of <see cref="SapGuiFailureCaptureOptions"/>, run against <see cref="SapGuiMock"/>.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class SapGuiMockFailureCaptureTests
{
	/// <summary>
	/// Verifies that nothing is captured unless capture is enabled.
	/// </summary>
	[Fact]
	public void Failure_CarriesNoCaptureByDefault()
	{
		// Arrange
		using SapGuiMock sap = new();
		ISapGuiSession session = sap.OpenSession();

		// Act
		SapGuiComponentNotFoundException exception = Assert.Throws<SapGuiComponentNotFoundException>(() => session.FindById("wnd[0]/usr/txtNONE"));

		// Assert
		Assert.Null(exception.ScreenCapture);
	}

	/// <summary>
	/// Verifies that each kind of failure carries the screen details and the image, and that no password is among them.
	/// </summary>
	/// <param name="failure">The failing operation.</param>
	[Theory]
	[InlineData("missing")]
	[InlineData("status")]
	[InlineData("read-only")]
	[InlineData("wait")]
	[InlineData("key")]
	public void Failure_CarriesTheScreen(string failure)
	{
		// Arrange
		using SapGuiMock sap = new(configure: static options => options.FailureCapture.Enabled = true);
		sap.Home.TextField("usr/txtMATERIAL", "4711");
		sap.Home.PasswordField("usr/pwdSECRET").Text = "hidden-value";
		sap.Home.Label("usr/lblFIXED", "Fixed");
		sap.Home.DisallowKey(SapGuiVKey.F8);
		sap.Home.Button("tbar[1]/btn[8]", "Run");
		sap.Home.Setup(SapGuiMockAction.Press("tbar[1]/btn[8]")).ReportsStatus(SapGuiMessageType.Error, "No authorization");
		ISapGuiSession session = sap.OpenSession();

		// Act
		SapGuiException exception = Assert.ThrowsAny<SapGuiException>(() =>
		{
			switch (failure)
			{
				case "missing":
					session.FindById("wnd[0]/usr/txtNONE");
					break;
				case "status":
					session.FindById<ISapGuiButton>("wnd[0]/tbar[1]/btn[8]").Press();
					session.ThrowIfStatusError();
					break;
				case "read-only":
					session.FindById("wnd[0]/usr/lblFIXED").Text = "x";
					break;
				case "wait":
					session.WaitForComponent<ISapGuiTextField>("wnd[0]/usr/txtNONE", TimeSpan.FromMilliseconds(30), TestContext.Current.CancellationToken);
					break;
				default:
					session.SendVKey(SapGuiVKey.F8);
					break;
			}
		});

		// Assert
		SapGuiScreenCapture capture = Assert.IsType<SapGuiScreenCapture>(exception.ScreenCapture);
		Assert.Empty(capture.Errors);
		Assert.Equal("SAP Easy Access", capture.WindowTitle);
		Assert.False(capture.Screenshot.IsEmpty);
		Assert.Contains(capture.Components, static component => component.Text == "4711");
		Assert.DoesNotContain("hidden-value", capture.ToString(), StringComparison.Ordinal);
		Assert.Null(capture.DetailsPath);
	}

	/// <summary>
	/// Verifies that the settings choose what is captured and that a folder receives the image and the details.
	/// </summary>
	[Fact]
	public void CaptureScreen_WritesWhatTheOptionsChoose()
	{
		string directory = Directory.CreateTempSubdirectory("sapgui-capture-").FullName;
		try
		{
			// Arrange
			using SapGuiMock sap = new(configure: options =>
			{
				options.FailureCapture.Directory = directory;
				options.FailureCapture.IncludeFieldValues = false;
			});
			sap.Home.TextField("usr/txtMATERIAL", "4711");

			// Act
			SapGuiScreenCapture capture = sap.OpenSession().CaptureScreen();

			// Assert
			Assert.True(File.Exists(capture.ScreenshotPath));
			using JsonDocument details = JsonDocument.Parse(File.ReadAllText(capture.DetailsPath!));
			Assert.Equal("SAP Easy Access", details.RootElement.GetProperty("window").GetString());
			Assert.DoesNotContain("4711", details.RootElement.GetRawText(), StringComparison.Ordinal);
		}
		finally
		{
			Directory.Delete(directory, recursive: true);
		}
	}

	/// <summary>
	/// Verifies that a refused logon carries the screen it was refused on.
	/// </summary>
	[Fact]
	public void Logon_CarriesTheScreenOfTheRefusal()
	{
		// Arrange
		using SapGuiMock sap = new(configure: static options => options.FailureCapture.Enabled = true);
		sap.AddUser("JSMITH", "secret-1");
		using ISapGuiApplication application = sap.Connector.Connect();

		// Act
		SapGuiLogonResult result = application.Logon("PRD", new SapGuiLogonRequest { Client = "100", User = "JSMITH", Password = "wrong" });
		SapGuiLogonException exception = Assert.Throws<SapGuiLogonException>(() => result.EnsureLoggedOn());

		// Assert
		Assert.Equal(SapGuiLogonStatus.InvalidLogon, result.Status);
		Assert.NotNull(result.ScreenCapture);
		Assert.Same(result.ScreenCapture, exception.ScreenCapture);
		Assert.Contains("incorrect", result.ScreenCapture.StatusMessage!.Text, StringComparison.Ordinal);
		Assert.DoesNotContain("wrong", result.ScreenCapture.ToString(), StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that the failures of the mock itself describe the open screens when capture is enabled.
	/// </summary>
	/// <param name="enabled">Whether capture is enabled.</param>
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public void MockFailure_DescribesTheScreenWhenEnabled(bool enabled)
	{
		// Arrange
		using SapGuiMock sap = new(configure: options => options.FailureCapture.Enabled = enabled);
		sap.Home.TextField("usr/txtMATERIAL", "4711");
		sap.OpenSession();

		// Act
		SapGuiMockException exception = Assert.Throws<SapGuiMockException>(() => sap.Verify(SapGuiMockAction.Transaction("MM03")));

		// Assert
		Assert.Equal(enabled, exception.Message.Contains("usr/txtMATERIAL '4711'", StringComparison.Ordinal));
	}
}
