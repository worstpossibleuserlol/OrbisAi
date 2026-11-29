#include "orbisai/conversation_codec.hpp"

#include <array>
#include <cstddef>
#include <cstdint>
#include <istream>
#include <limits>
#include <ostream>
#include <utility>

namespace orbisai {
namespace {

constexpr std::array<char, 4> kMagic{{'O', 'R', 'B', 'A'}};
constexpr std::uint16_t kVersion = 1;
constexpr std::size_t kMaxTitleBytes = 120;
constexpr std::size_t kMaxMessages = 512;
constexpr std::size_t kMaxMessageBytes = 256 * 1024;
constexpr std::size_t kMaxTotalTextBytes = 2 * 1024 * 1024;

void setError(std::string* error, const char* message) {
    if (error != nullptr) {
        *error = message;
    }
}

bool writeBytes(std::ostream& output, const char* bytes, std::size_t count) {
    if (count == 0) {
        return true;
    }
    output.write(bytes, static_cast<std::streamsize>(count));
    return static_cast<bool>(output);
}

bool readBytes(std::istream& input, char* bytes, std::size_t count) {
    if (count == 0) {
        return true;
    }
    input.read(bytes, static_cast<std::streamsize>(count));
    return static_cast<bool>(input);
}

template <typename UInt>
bool writeLittleEndian(std::ostream& output, UInt value) {
    static_assert(std::numeric_limits<UInt>::is_integer, "integer type required");
    static_assert(!std::numeric_limits<UInt>::is_signed, "unsigned type required");
    std::array<char, sizeof(UInt)> bytes{};
    for (std::size_t i = 0; i < bytes.size(); ++i) {
        bytes[i] = static_cast<char>((value >> (i * 8U)) & static_cast<UInt>(0xffU));
    }
    return writeBytes(output, bytes.data(), bytes.size());
}

template <typename UInt>
bool readLittleEndian(std::istream& input, UInt& value) {
    static_assert(std::numeric_limits<UInt>::is_integer, "integer type required");
    static_assert(!std::numeric_limits<UInt>::is_signed, "unsigned type required");
    std::array<unsigned char, sizeof(UInt)> bytes{};
    if (!readBytes(input, reinterpret_cast<char*>(bytes.data()), bytes.size())) {
        return false;
    }
    value = 0;
    for (std::size_t i = 0; i < bytes.size(); ++i) {
        value |= static_cast<UInt>(bytes[i]) << (i * 8U);
    }
    return true;
}

bool validRole(MessageRole role) {
    const auto value = static_cast<std::uint8_t>(role);
    return value <= static_cast<std::uint8_t>(MessageRole::Assistant);
}

// The ORBA format stores UTF-8. Validate strictly instead of allowing malformed
// byte sequences to enter portable storage and fail only in the managed reader.
bool validUtf8(const std::string& value) noexcept {
    const auto* bytes = reinterpret_cast<const unsigned char*>(value.data());
    std::size_t index = 0;
    while (index < value.size()) {
        const unsigned char first = bytes[index];
        if (first == 0U) {
            return false;
        }
        if (first <= 0x7fU) {
            ++index;
            continue;
        }

        std::size_t length = 0;
        std::uint32_t codePoint = 0;
        if (first >= 0xc2U && first <= 0xdfU) {
            length = 2;
            codePoint = first & 0x1fU;
        } else if (first >= 0xe0U && first <= 0xefU) {
            length = 3;
            codePoint = first & 0x0fU;
        } else if (first >= 0xf0U && first <= 0xf4U) {
            length = 4;
            codePoint = first & 0x07U;
        } else {
            return false;
        }

        if (length > value.size() - index) {
            return false;
        }
        for (std::size_t offset = 1; offset < length; ++offset) {
            const unsigned char continuation = bytes[index + offset];
            if ((continuation & 0xc0U) != 0x80U) {
                return false;
            }
            codePoint = (codePoint << 6U) | (continuation & 0x3fU);
        }

        if ((length == 2 && codePoint < 0x80U) ||
            (length == 3 && codePoint < 0x800U) ||
            (length == 4 && codePoint < 0x10000U) ||
            (codePoint >= 0xd800U && codePoint <= 0xdfffU) ||
            codePoint > 0x10ffffU) {
            return false;
        }
        index += length;
    }
    return true;
}

} // namespace

bool ConversationCodec::write(std::ostream& output, const Conversation& conversation,
                              std::string* error) {
    if (error != nullptr) {
        error->clear();
    }
    if (conversation.id == 0) {
        setError(error, "conversation ID must be non-zero");
        return false;
    }
    if (conversation.title.size() > kMaxTitleBytes) {
        setError(error, "conversation title exceeds 120 bytes");
        return false;
    }
    if (!validUtf8(conversation.title)) {
        setError(error, "conversation title is not valid UTF-8");
        return false;
    }
    if (conversation.messages.size() > kMaxMessages) {
        setError(error, "conversation contains too many messages");
        return false;
    }

    std::size_t totalTextBytes = conversation.title.size();
    for (const auto& message : conversation.messages) {
        if (!validRole(message.role)) {
            setError(error, "conversation contains an invalid message role");
            return false;
        }
        if (!validUtf8(message.text)) {
            setError(error, "conversation message is not valid UTF-8");
            return false;
        }
        if (message.text.size() > kMaxMessageBytes ||
            message.text.size() > kMaxTotalTextBytes - totalTextBytes) {
            setError(error, "conversation text exceeds storage limits");
            return false;
        }
        totalTextBytes += message.text.size();
    }

    if (!writeBytes(output, kMagic.data(), kMagic.size()) ||
        !writeLittleEndian(output, kVersion) ||
        !writeLittleEndian(output, conversation.id) ||
        !writeLittleEndian(output, conversation.updated_at_unix) ||
        !writeLittleEndian(output, static_cast<std::uint16_t>(conversation.title.size())) ||
        !writeLittleEndian(output, static_cast<std::uint16_t>(conversation.messages.size())) ||
        !writeBytes(output, conversation.title.data(), conversation.title.size())) {
        setError(error, "failed writing conversation header");
        return false;
    }

    for (const auto& message : conversation.messages) {
        const auto role = static_cast<std::uint8_t>(message.role);
        const auto length = static_cast<std::uint32_t>(message.text.size());
        if (!writeLittleEndian(output, role) ||
            !writeLittleEndian(output, length) ||
            !writeBytes(output, message.text.data(), message.text.size())) {
            setError(error, "failed writing conversation message");
            return false;
        }
    }

    if (!output) {
        setError(error, "conversation output stream failed");
        return false;
    }
    return true;
}

bool ConversationCodec::read(std::istream& input, Conversation& conversation,
                             std::string* error) {
    std::array<char, kMagic.size()> magic{};
    std::uint16_t version = 0;
    std::uint16_t titleLength = 0;
    std::uint16_t messageCount = 0;
    Conversation candidate;

    if (!readBytes(input, magic.data(), magic.size()) || magic != kMagic) {
        setError(error, "invalid or truncated conversation header");
        return false;
    }
    if (!readLittleEndian(input, version) || version != kVersion ||
        !readLittleEndian(input, candidate.id) ||
        !readLittleEndian(input, candidate.updated_at_unix) ||
        !readLittleEndian(input, titleLength) ||
        !readLittleEndian(input, messageCount)) {
        setError(error, "unsupported version or truncated conversation header");
        return false;
    }
    if (candidate.id == 0) {
        setError(error, "conversation ID must be non-zero");
        return false;
    }
    if (titleLength > kMaxTitleBytes || messageCount > kMaxMessages) {
        setError(error, "conversation header exceeds storage limits");
        return false;
    }

    candidate.title.resize(titleLength);
    if (!readBytes(input, candidate.title.data(), candidate.title.size())) {
        setError(error, "truncated conversation title");
        return false;
    }
    if (!validUtf8(candidate.title)) {
        setError(error, "conversation title is not valid UTF-8");
        return false;
    }

    std::size_t totalTextBytes = candidate.title.size();
    candidate.messages.reserve(messageCount);
    for (std::uint16_t i = 0; i < messageCount; ++i) {
        std::uint8_t roleValue = 0;
        std::uint32_t messageLength = 0;
        if (!readLittleEndian(input, roleValue) ||
            !readLittleEndian(input, messageLength)) {
            setError(error, "truncated conversation message header");
            return false;
        }
        if (roleValue > static_cast<std::uint8_t>(MessageRole::Assistant) ||
            messageLength > kMaxMessageBytes ||
            messageLength > kMaxTotalTextBytes - totalTextBytes) {
            setError(error, "conversation message is invalid or exceeds storage limits");
            return false;
        }

        ChatMessage message;
        message.role = static_cast<MessageRole>(roleValue);
        message.text.resize(messageLength);
        if (!readBytes(input, message.text.data(), message.text.size())) {
            setError(error, "truncated conversation message body");
            return false;
        }
        if (!validUtf8(message.text)) {
            setError(error, "conversation message is not valid UTF-8");
            return false;
        }
        totalTextBytes += message.text.size();
        candidate.messages.push_back(std::move(message));
    }

    if (input.peek() != std::char_traits<char>::eof()) {
        setError(error, "unexpected trailing data after conversation");
        return false;
    }

    conversation = std::move(candidate);
    if (error != nullptr) {
        error->clear();
    }
    return true;
}

} // namespace orbisai
