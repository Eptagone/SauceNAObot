// Copyright (c) 2026 Quetzal Rivera.
// Licensed under the GNU General Public License v3.0, See LICENCE in the project root for license information.

using SauceNAO.App.Services.Media;
using SauceNAO.Core;
using SauceNAO.Core.Data;
using SauceNAO.Core.Entities;
using SauceNAO.Core.Exceptions.Media;
using Telegram.BotAPI.AvailableTypes;
using Telegram.BotAPI.Stickers;

namespace SauceNAO.Tests;

public class MediaExtractorTests
{
    private const int OverLimitBytes = (20 * 1024 * 1024) + 1;

    private sealed class RecordingMediaFileRepository(MediaFile? existing = null)
        : IMediaFileRepository
    {
        public int InsertCount { get; private set; }

        public Task<int> CountAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(existing is null ? 0 : 1);

        public Task DeleteAsync(MediaFile entity, CancellationToken cancellationToken = default) =>
            Task.CompletedTask;

        public Task<MediaFile?> GetByFileUniqueIdAsync(
            string fileUniqueId,
            CancellationToken cancellationToken
        ) => Task.FromResult(existing?.FileUniqueId == fileUniqueId ? existing : null);

        public Task<int> DeleteUnreferencedOlderThanAsync(
            DateTimeOffset cutoff,
            CancellationToken cancellationToken = default
        ) => Task.FromResult(0);

        public Task<MediaFile> InsertAsync(
            MediaFile entity,
            CancellationToken cancellationToken = default
        )
        {
            this.InsertCount++;
            return Task.FromResult(entity);
        }

        public Task<MediaFile> UpdateAsync(
            MediaFile entity,
            CancellationToken cancellationToken = default
        ) => Task.FromResult(entity);
    }

    [Test]
    public async Task ExtractAsync_Photo_SelectsLargestUnder20MB()
    {
        var repo = new RecordingMediaFileRepository();
        var extractor = new MediaExtractor(repo);
        var message = new Message
        {
            Photo =
            [
                new PhotoSize
                {
                    FileUniqueId = "u1",
                    FileId = "small",
                    FileSize = 10_000,
                },
                new PhotoSize
                {
                    FileUniqueId = "u2",
                    FileId = "medium",
                    FileSize = 500_000,
                },
                new PhotoSize
                {
                    FileUniqueId = "u3",
                    FileId = "huge",
                    FileSize = OverLimitBytes,
                },
            ],
        };

        var target = await extractor.ExtractAsync(message, default);

        await Assert.That(target).IsNotNull();
        await Assert.That(target!.Media.FileId).IsEqualTo("medium");
        await Assert.That(target.Media.MediaType).IsEqualTo(TelegramMediaType.Photo);
        await Assert.That(repo.InsertCount).IsEqualTo(1);
    }

    [Test]
    public async Task ExtractAsync_Photo_AllOverLimit_ThrowsTooBigFile()
    {
        var extractor = new MediaExtractor(new RecordingMediaFileRepository());
        var message = new Message
        {
            Photo =
            [
                new PhotoSize
                {
                    FileUniqueId = "u1",
                    FileId = "huge",
                    FileSize = OverLimitBytes,
                },
            ],
        };

        await Assert
            .That(() => extractor.ExtractAsync(message, default))
            .Throws<TooBigFileException>();
    }

    [Test]
    public async Task ExtractAsync_Document_ValidatesMimeType()
    {
        var extractor = new MediaExtractor(new RecordingMediaFileRepository());

        var valid = await extractor.ExtractAsync(
            new Message
            {
                Document = new Document
                {
                    FileUniqueId = "d1",
                    FileId = "f1",
                    MimeType = "image/png",
                },
            },
            default
        );
        await Assert.That(valid?.Media.MediaType).IsEqualTo(TelegramMediaType.Document);

        await Assert
            .That(() =>
                extractor.ExtractAsync(
                    new Message
                    {
                        Document = new Document
                        {
                            FileUniqueId = "d2",
                            FileId = "f2",
                            MimeType = "application/pdf",
                        },
                    },
                    default
                )
            )
            .Throws<UnsupportedFormatException>();

        await Assert
            .That(() =>
                extractor.ExtractAsync(
                    new Message
                    {
                        Document = new Document
                        {
                            FileUniqueId = "d3",
                            FileId = "f3",
                            MimeType = null,
                        },
                    },
                    default
                )
            )
            .Throws<InvalidPhotoException>();
    }

    [Test]
    public async Task ExtractAsync_Sticker_HandlesStaticAndAnimatedThumbnails()
    {
        var extractor = new MediaExtractor(new RecordingMediaFileRepository());

        var staticSticker = await extractor.ExtractAsync(
            new Message
            {
                Sticker = new Sticker { FileUniqueId = "s1", FileId = "sf1" },
            },
            default
        );
        await Assert.That(staticSticker?.Media.ThumbnailFileId).IsNull();

        var animatedWithThumb = await extractor.ExtractAsync(
            new Message
            {
                Sticker = new Sticker
                {
                    FileUniqueId = "s2",
                    FileId = "sf2",
                    IsAnimated = true,
                    Thumbnail = new PhotoSize
                    {
                        FileUniqueId = "t2",
                        FileId = "tf2",
                        FileSize = 5_000,
                    },
                },
            },
            default
        );
        await Assert.That(animatedWithThumb?.Media.ThumbnailFileId).IsEqualTo("tf2");

        await Assert
            .That(() =>
                extractor.ExtractAsync(
                    new Message
                    {
                        Sticker = new Sticker
                        {
                            FileUniqueId = "s3",
                            FileId = "sf3",
                            IsVideo = true,
                            Thumbnail = null,
                        },
                    },
                    default
                )
            )
            .Throws<UnsupportedFormatException>();
    }

    [Test]
    public async Task ExtractAsync_Video_UsesThumbnailOrEnforcesFileSizeLimit()
    {
        var extractor = new MediaExtractor(new RecordingMediaFileRepository());

        var withThumb = await extractor.ExtractAsync(
            new Message
            {
                Video = new Video
                {
                    FileUniqueId = "v1",
                    FileId = "vf1",
                    MimeType = "video/mp4",
                    FileSize = OverLimitBytes,
                    Thumbnail = new PhotoSize
                    {
                        FileUniqueId = "vt1",
                        FileId = "vtf1",
                        FileSize = 8_000,
                    },
                },
            },
            default
        );
        await Assert.That(withThumb?.Media.ThumbnailFileId).IsEqualTo("vtf1");

        await Assert
            .That(() =>
                extractor.ExtractAsync(
                    new Message
                    {
                        Video = new Video
                        {
                            FileUniqueId = "v2",
                            FileId = "vf2",
                            MimeType = "video/mp4",
                            FileSize = OverLimitBytes,
                            Thumbnail = null,
                        },
                    },
                    default
                )
            )
            .Throws<TooBigFileException>();
    }

    [Test]
    public async Task ExtractAsync_ReusesExistingMediaWithoutDuplicateInsert()
    {
        var existing = new MediaFile("u-existing", "f-existing")
        {
            MediaType = TelegramMediaType.Photo,
        };
        var repo = new RecordingMediaFileRepository(existing);
        var extractor = new MediaExtractor(repo);

        var target = await extractor.ExtractAsync(
            new Message
            {
                Photo = [new PhotoSize { FileUniqueId = "u-existing", FileId = "f-new" }],
            },
            default
        );

        await Assert.That(target?.Media).IsSameReferenceAs(existing);
        await Assert.That(repo.InsertCount).IsEqualTo(0);
    }

    [Test]
    public async Task DeepExtractAsync_ReadsReplyMessageAndPreservesContextOnFailure()
    {
        var extractor = new MediaExtractor(new RecordingMediaFileRepository());

        var replyOk = new Message
        {
            MessageId = 5,
            Photo =
            [
                new PhotoSize
                {
                    FileUniqueId = "ru1",
                    FileId = "rf1",
                    FileSize = 1_000,
                },
            ],
        };
        var cmdOk = new Message { MessageId = 6, ReplyToMessage = replyOk };

        var target = await extractor.DeepExtractAsync(cmdOk, default);
        await Assert.That(target?.Message).IsSameReferenceAs(cmdOk);
        await Assert.That(target?.MediaMessage).IsSameReferenceAs(replyOk);

        var replyBad = new Message
        {
            MessageId = 7,
            Document = new Document
            {
                FileUniqueId = "rd1",
                FileId = "rdf1",
                MimeType = "application/zip",
            },
        };
        var cmdBad = new Message { MessageId = 8, ReplyToMessage = replyBad };

        var ex = await Assert
            .That(() => extractor.DeepExtractAsync(cmdBad, default))
            .Throws<UnsupportedFormatException>();
        await Assert.That(ex!.ReceivedMessage).IsSameReferenceAs(cmdBad);
        await Assert.That(ex.MediaMessage).IsSameReferenceAs(replyBad);
    }
}
