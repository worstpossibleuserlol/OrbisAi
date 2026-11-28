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

    Conversation oversized;
    oversized.title = "Too large";
    oversized.messages.push_back({MessageRole::User, std::string(16 * 1024 + 1, 'x')});
    std::stringstream oversizedOutput(std::ios::in | std::ios::out | std::ios::binary);
    assert(!ConversationCodec::write(oversizedOutput, oversized, &error));

    std::string corrupted = encoded.str();
    corrupted[0] = 'X';
    std::stringstream corruptedInput(corrupted, std::ios::in | std::ios::binary);
    assert(!ConversationCodec::read(corruptedInput, untouched, &error));

    std::cout << "conversation codec tests passed\n";
    return 0;
}
