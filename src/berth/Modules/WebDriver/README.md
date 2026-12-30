# GoldBull.Berth.Modules.WebDriver

A throwaway Selenium WebDriver container for browser tests, with an optional video recording. The package is built on
`GoldBull.Berth` and is based on a modified copy of the WebDriver module of
[Testcontainers for .NET](https://github.com/testcontainers/testcontainers-dotnet).

```csharp
WebDriverContainer webDriver = new WebDriverBuilder("selenium/standalone-chrome:110.0@sha256:67185e70f55740ebe1920b132169ad9904c3fd6115ade639e0fe231b1ec5d4f7").Build();

await webDriver.StartAsync(cancellationToken);

RemoteWebDriver driver = new(new Uri(webDriver.GetConnectionString()), new ChromeOptions());
```

`GetNetwork` returns the network of the container, to reach other containers from the browser. `WithRecording` adds a
second container that records the screen; stop the WebDriver container, then save the video with `ExportVideoAsync`.

The images are large: about 550 MB for Chrome and 120 MB for the recording, to download. The package needs a
[container runtime that Berth supports](https://saileshbellamkonda.github.io/dotnet-projects/berth/runtimes.html).

**Licences:** the images are not covered by the licence of this package. Selenium is published under the Apache License
2.0. The browser image holds its browser under the browser vendor's terms (Google Chrome and Microsoft Edge are not open
source). Running the Chrome image accepts [Google's Chrome terms](https://www.google.com/chrome/terms/).

**FFmpeg in the recording image:** the default image of `WithRecording`, `selenium/video:ffmpeg-4.3.1-20230306`, takes
FFmpeg from a build configured with `--enable-gpl`, `--enable-nonfree` and `libfdk_aac`. FFmpeg's license file says that
the binaries of a `--enable-nonfree` build are **not redistributable**. Later `selenium/video` images, up to
`ffmpeg-9.0.3-20261212`, are built with `--enable-nonfree` too. Do not pass such an image on, and give `WithRecording`
another image if that does not fit you.

Runtimes that this module is tested on: [the Berth modules guide](https://saileshbellamkonda.github.io/dotnet-projects/berth/modules.html).
