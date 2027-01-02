// Copyright (c) 2026 Quetzal Rivera.
// Licensed under the GNU General Public License v3.0, See LICENCE in the project root for license information.

using Telegram.BotAPI.AvailableTypes;

namespace SauceNAO.Core.Exceptions;

/// <summary>
/// Defines a method to handle message exceptions
/// </summary>
public interface IMessageExceptionHandler
{
    /// <summary>
    /// Tries to handle the given message exception
    /// </summary>
    /// <param name="exception">The message exception</param>
    /// <param name="cancellationToken">Cancellation token to cancel the operation</param>
    /// <returns>A task that represents the asynchronous operation</returns>
    Task<bool> TryHandleAsync(MessageException exception, CancellationToken cancellationToken);
}

/// <summary>
/// Base class for all exceptions thrown by the bot when processing a message.
/// </summary>
/// <param name="receivedMessage">The telegram message that triggered the exception</param>
/// <param name="innerException">The inner exception, if any</param>
public abstract class MessageException(Message receivedMessage, Exception? innerException = null)
    : Exception(null, innerException)
{
    /// <summary>
    /// The message sent by the user that triggered the exception
    /// </summary>
    public Message ReceivedMessage { get; set; } = receivedMessage;

    /// <summary>
    /// If the bot already replied to the user, this is the message that was sent
    /// </summary>
    public Message? SentMessage { get; set; }
}

/// <summary>
/// Thrown when a command failed to execute
/// </summary>
/// <param name="commandName">Command name</param>
/// <param name="message">The message sent by the user that triggered the exception</param>
/// <param name="innerException">The inner exception</param>
public class CommandException(string commandName, Message message, Exception? innerException)
    : MessageException(message, innerException)
{
    /// <summary>
    /// Command name
    /// </summary>
    public readonly string CommandName = commandName;
}

/// <summary>
/// Thrown when the bot is unable to download a file from Telegram
/// </summary>
/// <param name="receivedMessage">The message sent by the user that triggered the exception</param>
/// <param name="downloadUrl">The url used to download the file</param>
/// <param name="innerException">The inner exception, if any</param>
public sealed class DownloadFailedException(
    Message receivedMessage,
    string downloadUrl,
    Exception innerException
) : MessageException(receivedMessage, innerException)
{
    /// <summary>
    /// The url used to download the file
    /// </summary>
    public string DownloadUrl { get; } = downloadUrl;
}

/// <summary>
/// Thrown when FFmpeg throws an exception
/// </summary>
/// <param name="message">The error message</param>
public class FFmpegException(string message) : Exception(message) { }

/// <summary>
/// Thrown when the bot is unable to process a request because the specified language code is invalid
/// </summary>
/// <param name="receivedMessage">The message sent by the user that triggered the exception</param>
/// <param name="languageCode">The language code that caused the exception</param>
public sealed class InvalidLanguageCodeException(Message receivedMessage, string languageCode)
    : MessageException(receivedMessage)
{
    public string LanguageCode = languageCode;
}

/// <summary>
/// Thrown when the bot is unable to process a request because the application url is missing
/// </summary>
/// <param name="receivedMessage">The message sent by the user that triggered the exception</param>
public sealed class MissingApplicationUrlException(Message receivedMessage)
    : MessageException(receivedMessage) { }

/// <summary>
/// Thrown when an unknown exception occurs while processing a message
/// </summary>
/// <param name="receivedMessage">The telegram message that triggered the exception</param>
/// <param name="innerException">The inner exception, if any</param>
public sealed class UnknownMessageException(Message receivedMessage, Exception innerException)
    : MessageException(receivedMessage, innerException) { }
