#include "orbisai/chat_ui_state.hpp"

#include <cassert>
#include <iostream>

int main() {
    using namespace orbisai;

    assert(mapDs4Control(Ds4Control::Cross) == ControllerAction::Confirm);
    assert(mapDs4Control(Ds4Control::Circle) == ControllerAction::Back);

    ChatUiState state;
    state.message_count = 3;

    applyControllerAction(state, ControllerAction::NavigateUp);
    assert(!state.composer_focused);
    assert(state.selected_message == 2);

    applyControllerAction(state, ControllerAction::NavigateUp);
    assert(state.selected_message == 1);

    applyControllerAction(state, ControllerAction::NavigateDown);
    assert(state.selected_message == 2);

    applyControllerAction(state, ControllerAction::NavigateDown);
    assert(state.composer_focused);

    state.max_scroll_offset = 1;
    applyControllerAction(state, ControllerAction::ScrollNext);
    assert(state.scroll_offset == 1);
    applyControllerAction(state, ControllerAction::ScrollNext);
    assert(state.scroll_offset == 1);
    applyControllerAction(state, ControllerAction::ScrollPrevious);
    assert(state.scroll_offset == 0);

    state.generation_active = true;
    applyControllerAction(state, ControllerAction::StopGeneration);
    assert(!state.generation_active);

    state.screen = ChatScreen::Settings;
    applyControllerAction(state, ControllerAction::Back);
    assert(state.screen == ChatScreen::Conversation);

    applyControllerAction(state, ControllerAction::NewConversation);
    assert(state.message_count == 0);
    assert(state.max_scroll_offset == 0);
    assert(state.composer_focused);

    // An empty conversation must keep focus in the composer on Up.
    ChatUiState empty;
    applyControllerAction(empty, ControllerAction::NavigateUp);
    assert(empty.composer_focused);
    assert(empty.selected_message == 0);

    // Shrinking the message list must clamp a stale selection to the last item.
    state.message_count = 1;
    state.selected_message = 2;
    state.composer_focused = false;
    applyControllerAction(state, ControllerAction::NavigateUp);
    assert(state.selected_message == 0);

    // Removing the final message while it is selected returns focus to the composer.
    state.message_count = 0;
    state.composer_focused = false;
    state.selected_message = 0;
    applyControllerAction(state, ControllerAction::NavigateUp);
    assert(state.composer_focused);

    // Scroll offset is clamped when the viewport/content range shrinks.
    state.scroll_offset = 9;
    state.max_scroll_offset = 2;
    applyControllerAction(state, ControllerAction::ScrollNext);
    assert(state.scroll_offset == 2);

    // A new conversation also dismisses stale exit confirmation state.
    state.show_exit_confirmation = true;
    applyControllerAction(state, ControllerAction::NewConversation);
    assert(!state.show_exit_confirmation);

    std::cout << "controller state tests passed\n";
    return 0;
}
