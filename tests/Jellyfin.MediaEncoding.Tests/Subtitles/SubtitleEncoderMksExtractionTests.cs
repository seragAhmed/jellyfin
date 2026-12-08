using System;
using System.Collections.Generic;
using System.IO;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using MediaBrowser.Controller.Configuration;
using MediaBrowser.Controller.IO;
using MediaBrowser.Controller.Library;
using MediaBrowser.Controller.MediaEncoding;
using MediaBrowser.MediaEncoding.Subtitles;
using MediaBrowser.Model.Dto;
using MediaBrowser.Model.Entities;
using MediaBrowser.Model.IO;
using MediaBrowser.Model.MediaInfo;
using Microsoft.Extensions.Logging;
using Moq;
using Xunit;

namespace Jellyfin.MediaEncoding.Subtitles.Tests;

public sealed class SubtitleEncoderMksExtractionTests : IDisposable
{
    private const string MksPath = "/media/episode.mks";
    private const string MksInputArgument = "file:\"/media/episode.mks\"";

    // Never started: the test only needs the arguments ffmpeg would have been started with.
    private const string EncoderPath = "jellyfin-test-missing-ffmpeg";

    private readonly string _cachePath = Path.Combine(Path.GetTempPath(), "jellyfin-mks-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_cachePath))
        {
            Directory.Delete(_cachePath, true);
        }
    }

    [Fact]
    public async Task ExtractAllExtractableSubtitles_ExternalMks_KeepsTimestamps()
    {
        var logger = new CollectingLogger();
        var encoder = CreateEncoder(logger);
        var mediaSource = new MediaSourceInfo
        {
            Id = Guid.NewGuid().ToString("N"),
            Path = "/media/episode.mkv",
            Protocol = MediaProtocol.File,
            MediaStreams =
            [
                new MediaStream { Index = 0, Type = MediaStreamType.Video, Codec = "h264" },
                new MediaStream
                {
                    Index = 1,
                    Type = MediaStreamType.Subtitle,
                    Codec = "ass",
                    Path = MksPath,
                    IsExternal = true,
                    SupportsExternalStream = true
                }
            ]
        };

        await encoder.ExtractAllExtractableSubtitles(mediaSource, CancellationToken.None);

        // An MKS file that starts later than the video must not be rebased to zero
        var invocation = Assert.Single(logger.Messages, m => m.StartsWith(EncoderPath, StringComparison.Ordinal));
        Assert.Contains($"-i {MksInputArgument} -copyts -map 0:0 ", invocation, StringComparison.Ordinal);
    }

    private SubtitleEncoder CreateEncoder(ILogger<SubtitleEncoder> logger)
    {
        var mediaEncoder = new Mock<IMediaEncoder>();
        mediaEncoder.SetupGet(x => x.EncoderPath).Returns(EncoderPath);
        mediaEncoder
            .Setup(x => x.GetInputArgument(MksPath, It.IsAny<MediaSourceInfo>()))
            .Returns(MksInputArgument);

        var pathManager = new Mock<IPathManager>();
        pathManager
            .Setup(x => x.GetSubtitlePath(It.IsAny<string>(), It.IsAny<int>(), It.IsAny<string>()))
            .Returns((string _, int streamIndex, string extension) => Path.Combine(_cachePath, streamIndex + extension));

        return new SubtitleEncoder(
            logger,
            Mock.Of<IFileSystem>(),
            mediaEncoder.Object,
            Mock.Of<IHttpClientFactory>(),
            Mock.Of<IMediaSourceManager>(),
            Mock.Of<ISubtitleParser>(),
            pathManager.Object,
            Mock.Of<IServerConfigurationManager>());
    }

    private sealed class CollectingLogger : ILogger<SubtitleEncoder>
    {
        public List<string> Messages { get; } = [];

        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull
            => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
            => Messages.Add(formatter(state, exception));
    }
}
