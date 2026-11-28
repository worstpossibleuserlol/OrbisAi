#pragma once

#include "orbisai/controller_actions.hpp"

#include <cstddef>
#include <cstdint>

namespace orbisai {

enum class ChatScreen : std::uint8_t {
    Conversation,
    ConversationList,
    Settings,
    ModelStatus
};

struct ChatUiState {
    ChatScreen screen = ChatScreen::Conversation;
    std::size_t selected_message = 0;
    std::size_t message_count = 0;
    std::size_t scroll_offset = 0;
    std::size_t max_scroll_offset = 0;
    bool composer_focused = true;
    bool generation_active = false;
    bool show_exit_confirmation = false;
};

void applyControllerAction(ChatUiState& state, ControllerAction action) noexcept;

} // namespace orbisai
