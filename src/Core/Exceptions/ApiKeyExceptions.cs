// Copyright (c) 2026 Quetzal Rivera.
// Licensed under the GNU General Public License v3.0, See LICENCE in the project root for license information.

using Telegram.BotAPI.AvailableTypes;

namespace SauceNAO.Core.Exceptions.ApiKeys;

/// <summary>
/// Base class for all exceptions thrown by the bot when processing the api key command and related services
/// </summary>
/// <param name="receivedMessage">The message sent by the user that triggered the exception</param>
/// <param name="innerException">The inner exception, if any</param>
public abstract class ApiKeyException(Message receivedMessage, Exception? innerException = null)
    : MessageException(receivedMessage, innerException) { }

/// <summary>
/// Thrown when the user attempts to create an api key that already exists
/// </summary>
/// <param name="receivedMessage">The message sent by the user that triggered the exception</param>
public sealed class ApiKeyAlreadyExistsException(Message receivedMessage)
    : ApiKeyException(receivedMessage) { }

/// <summary>
/// Thrown when the user attempts to create an api key with a name that already exists
/// </summary>
/// <param name="receivedMessage">The message sent by the user that triggered the exception</param>
public sealed class ApiKeyNameAlreadyExistsException(Message receivedMessage)
    : ApiKeyException(receivedMessage) { }

/// <summary>
/// Thrown when the user attempts to add a non-premium api key
/// </summary>
/// <param name="receivedMessage">The message sent by the user that triggered the exception</param>
public sealed class ApiKeyNotPremiumException(Message receivedMessage)
    : ApiKeyException(receivedMessage) { }

/// <summary>
/// Thrown when the bot is unable to validate the api key.
/// </summary>
/// <param name="receivedMessage">The message sent by the user that triggered the exception</param>
/// <param name="innerException">The inner exception, if any</param>
public sealed class ApiKeyValidationException(
    Message receivedMessage,
    Exception? innerException = null
) : ApiKeyException(receivedMessage, innerException) { }
