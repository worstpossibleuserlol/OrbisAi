#pragma once

#include <cstdint>
#include <string>
#include <vector>

namespace orbisai {

enum class MessageRole : std::uint8_t {
    System = 0,
    User = 1,
    Assistant = 2
};

struct ChatMessage {
    MessageRole role = MessageRole::User;
    std::string text;
};

struct Conversation {
    std::uint64_t id = 0;
    std::uint64_t updated_at_unix = 0;
    std::string title;
    std::vector<ChatMessage> messages;
};

} // namespace orbisai
