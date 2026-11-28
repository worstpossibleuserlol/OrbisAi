#pragma once

#include "orbisai/conversation.hpp"

#include <iosfwd>
#include <string>

namespace orbisai {

class ConversationCodec {
public:
    static bool write(std::ostream& output, const Conversation& conversation,
                      std::string* error = nullptr);
    static bool read(std::istream& input, Conversation& conversation,
                     std::string* error = nullptr);
};

} // namespace orbisai
