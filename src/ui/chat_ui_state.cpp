#include "orbisai/chat_ui_state.hpp"

namespace orbisai {

void applyControllerAction(ChatUiState& state, ControllerAction action) noexcept {
    // Lists can shrink after deleting messages or switching conversations.
    // Clamp stale view state before applying a new navigation action.
    if (state.message_count == 0) {
        state.selected_message = 0;
        state.composer_focused = true;
    } else if (state.selected_message >= state.message_count) {
        state.selected_message = state.message_count - 1;
    }
    if (state.scroll_offset > state.max_scroll_offset) {
        state.scroll_offset = state.max_scroll_offset;
    }

    switch (action) {
        case ControllerAction::NavigateUp:
            if (state.composer_focused && state.message_count != 0) {
                state.composer_focused = false;
                state.selected_message = state.message_count - 1;
            } else if (!state.composer_focused && state.message_count != 0 &&
                       state.selected_message > 0) {
                --state.selected_message;
            }
            break;

        case ControllerAction::NavigateDown:
            if (!state.composer_focused &&
                state.message_count != 0 &&
                state.selected_message < state.message_count - 1) {
                ++state.selected_message;
            } else {
                state.composer_focused = true;
            }
            break;

        case ControllerAction::ScrollPrevious:
            if (state.scroll_offset > 0) {
                --state.scroll_offset;
            }
            break;

        case ControllerAction::ScrollNext:
            if (state.scroll_offset < state.max_scroll_offset) {
                ++state.scroll_offset;
            }
            break;

        case ControllerAction::StopGeneration:
            state.generation_active = false;
            break;

        case ControllerAction::Back:
            if (state.show_exit_confirmation) {
                state.show_exit_confirmation = false;
            } else if (state.screen != ChatScreen::Conversation) {
                state.screen = ChatScreen::Conversation;
            }
            break;

        case ControllerAction::OpenSettings:
            state.screen = ChatScreen::Settings;
            break;

        case ControllerAction::NewConversation:
            state.screen = ChatScreen::Conversation;
            state.selected_message = 0;
            state.message_count = 0;
            state.scroll_offset = 0;
            state.max_scroll_offset = 0;
            state.composer_focused = true;
            state.generation_active = false;
            state.show_exit_confirmation = false;
            break;

        case ControllerAction::NavigateLeft:
        case ControllerAction::NavigateRight:
        case ControllerAction::Confirm:
        case ControllerAction::None:
            break;
    }
}

} // namespace orbisai
