#include "orbisai/conversation_codec.hpp"

#include <cassert>
#include <iostream>
#include <sstream>
#include <string>

using orbisai::ChatMessage;
using orbisai::Conversation;
using orbisai::ConversationCodec;
using orbisai::MessageRole;

int main() {
    Conversation original;
    original.id = 42;
    original.updated_at_unix = 1795860000;
    original.title = "First local chat";
    original.messages = {
        {MessageRole::User, "Hello, OrbisAI."},
        {MessageRole::Assistant, "Hello! I am running locally."}
    };

    std::stringstream encoded(std::ios::in | std::ios::out | std::ios::binary);
    std::string error;
    assert(ConversationCodec::write(encoded, original, &error));
    encoded.seekg(0);

    Conversation decoded;
    assert(ConversationCodec::read(encoded, decoded, &error));
    assert(decoded.id == original.id);
    assert(decoded.updated_at_unix == original.updated_at_unix);
    assert(decoded.title == original.title);
    assert(decoded.messages.size() == original.messages.size());
    assert(decoded.messages[0].role == original.messages[0].role);
    assert(decoded.messages[0].text == original.messages[0].text);
    assert(decoded.messages[1].role == original.messages[1].role);
    assert(decoded.messages[1].text == original.messages[1].text);

    std::string truncated = encoded.str();
    truncated.pop_back();
    std::stringstream truncatedInput(truncated, std::ios::in | std::ios::binary);
    Conversation untouched;
    untouched.title = "keep this value";
    assert(!ConversationCodec::read(truncatedInput, untouched, &error));
    assert(untouched.title == "keep this value");

    Conversation largeResponse;
    largeResponse.id = 43;
    largeResponse.title = "Long local response";
    largeResponse.messages.push_back({MessageRole::Assistant, std::string(200 * 1024, 'x')});
    std::stringstream largeOutput(std::ios::in | std::ios::out | std::ios::binary);
    assert(ConversationCodec::write(largeOutput, largeResponse, &error));
    largeOutput.seekg(0);
    Conversation largeDecoded;
    assert(ConversationCodec::read(largeOutput, largeDecoded, &error));
    assert(largeDecoded.messages[0].text.size() == 200 * 1024);

    Conversation oversized;
    oversized.id = 44;
    oversized.title = "Too large";
    oversized.messages.push_back({MessageRole::User, std::string(256 * 1024 + 1, 'x')});
    std::stringstream oversizedOutput(std::ios::in | std::ios::out | std::ios::binary);
    assert(!ConversationCodec::write(oversizedOutput, oversized, &error));

    std::string corrupted = encoded.str();
    corrupted[0] = 'X';
    std::stringstream corruptedInput(corrupted, std::ios::in | std::ios::binary);
    assert(!ConversationCodec::read(corruptedInput, untouched, &error));

    Conversation zeroId = original;
    zeroId.id = 0;
    std::stringstream zeroIdOutput(std::ios::in | std::ios::out | std::ios::binary);
    assert(!ConversationCodec::write(zeroIdOutput, zeroId, &error));

    std::string staleWriteError = "previous write error";
    std::stringstream freshOutput(std::ios::in | std::ios::out | std::ios::binary);
    assert(ConversationCodec::write(freshOutput, original, &staleWriteError));
    assert(staleWriteError.empty());

    Conversation invalidUtf8 = original;
    invalidUtf8.title = std::string("bad ") + static_cast<char>(0xff);
    std::stringstream invalidTitleOutput(std::ios::in | std::ios::out | std::ios::binary);
    assert(!ConversationCodec::write(invalidTitleOutput, invalidUtf8, &error));

    invalidUtf8 = original;
    invalidUtf8.messages[0].text = std::string("bad ") + static_cast<char>(0xc0);
    std::stringstream invalidMessageOutput(std::ios::in | std::ios::out | std::ios::binary);
    assert(!ConversationCodec::write(invalidMessageOutput, invalidUtf8, &error));

    invalidUtf8 = original;
    invalidUtf8.messages[0].text = std::string("before") + char(0) + "after";
    std::stringstream nulMessageOutput(std::ios::in | std::ios::out | std::ios::binary);
    assert(!ConversationCodec::write(nulMessageOutput, invalidUtf8, &error));

    std::string invalidTitleArchive = encoded.str();
    // ORBA title bytes begin after magic, version, IDs, timestamp and lengths.
    invalidTitleArchive[26] = static_cast<char>(0xff);
    std::stringstream invalidTitleInput(invalidTitleArchive, std::ios::in | std::ios::binary);
    assert(!ConversationCodec::read(invalidTitleInput, untouched, &error));

    std::string zeroIdArchive = encoded.str();
    for (std::size_t i = 6; i < 14; ++i) zeroIdArchive[i] = 0;
    std::stringstream zeroIdInput(zeroIdArchive, std::ios::in | std::ios::binary);
    assert(!ConversationCodec::read(zeroIdInput, untouched, &error));

    std::cout << "conversation codec tests passed\n";
    return 0;
}
