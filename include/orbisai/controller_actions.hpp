#pragma once

#include <cstdint>

namespace orbisai {

enum class Ds4Control : std::uint8_t {
    DpadUp,
    DpadDown,
    DpadLeft,
    DpadRight,
    Cross,
    Circle,
    Square,
    Triangle,
    Options,
    Share,
    L1,
    R1,
    L2,
    R2,
    Touchpad
};

enum class ControllerAction : std::uint8_t {
    None,
    NavigateUp,
    NavigateDown,
    NavigateLeft,
    NavigateRight,
    Confirm,
    Back,
    StopGeneration,
    NewConversation,
    OpenSettings,
    ScrollPrevious,
    ScrollNext
};

// Logical mapping only. SDL/Orbis input code should convert platform events to
// Ds4Control so UI behavior is independent of raw button-index differences.
constexpr ControllerAction mapDs4Control(Ds4Control control) noexcept {
    switch (control) {
        case Ds4Control::DpadUp:    return ControllerAction::NavigateUp;
        case Ds4Control::DpadDown:  return ControllerAction::NavigateDown;
        case Ds4Control::DpadLeft:  return ControllerAction::NavigateLeft;
        case Ds4Control::DpadRight: return ControllerAction::NavigateRight;
        case Ds4Control::Cross:     return ControllerAction::Confirm;
        case Ds4Control::Circle:    return ControllerAction::Back;
        case Ds4Control::Square:    return ControllerAction::StopGeneration;
        case Ds4Control::Triangle:  return ControllerAction::NewConversation;
        case Ds4Control::Options:   return ControllerAction::OpenSettings;
        case Ds4Control::L1:        return ControllerAction::ScrollPrevious;
        case Ds4Control::R1:        return ControllerAction::ScrollNext;
        default:                    return ControllerAction::None;
    }
}

} // namespace orbisai
