// Copyright (c) 2026 Quetzal Rivera.
// Licensed under the GNU General Public License v3.0, See LICENCE in the project root for license information.

using Telegram.BotAPI.AvailableTypes;

namespace SauceNAO.Core.Exceptions.Sauce;

/// <summary>
/// Represents an exception thrown while processing a request to the SauceNAO API
/// </summary>
/// <param name="message">The error message</param>
/// <param name="innerException">The inner exception</param>
public class SauceNAOException(string? message = null, Exception? innerException = null)
    : Exception(message, innerException) { }

/// <summary>
/// Thrown when the api key is invalid or expired
/// </summary>
/// <param name="innerException">The inner exception</param>
public sealed class InvalidApiKeyException(Exception? innerException = null)
    : SauceNAOException(innerException: innerException) { }

/// <summary>
/// Thrown when the search limit has been reached for the user.
/// </summary>
/// <param name="innerException">The inner exception</param>
public sealed class SearchLimitReachedException(Exception innerException)
    : SauceNAOException(innerException: innerException) { }

/// <summary>
/// Thrown when an error occurs while looking for the image sauce of a message.
/// </summary>
/// <param name="receivedMessage">The telegram message that triggered the exception</param>
/// <param name="innerException">The inner exception, if any</param>
public class SauceException(Message receivedMessage, Exception? innerException = null)
    : MessageException(receivedMessage, innerException) { }

/// <summary>
/// Thrown when the user does not have any api keys to perform the search
/// </summary>
/// <param name="receivedMessage">The telegram message that triggered the exception</param>
/// <param name="innerException">The inner exception, if any</param>
public sealed class NoApiKeysException(Message receivedMessage, Exception? innerException = null)
    : SauceException(receivedMessage, innerException) { }

/// <summary>
/// Thrown when no sauce was found
/// </summary>
/// <param name="receivedMessage">The message sent by the user that triggered the exception</param>
/// <param name="mediaUrl">A temporary link to the media</param>
public sealed class SauceNotFoundException(Message receivedMessage, string mediaUrl)
    : SauceException(receivedMessage)
{
    /// <summary>
    /// A temporary link to the media
    /// </summary>
    public readonly string MediaUrl = mediaUrl;
}
