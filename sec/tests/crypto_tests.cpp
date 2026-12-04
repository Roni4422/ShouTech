// ShouTech SecEng — public AES-256-GCM API smoke tests.
#include "sec.h"

#include <array>
#include <cstdint>
#include <cstdio>
#include <cstring>

using shoutech::security::status;

static int failures = 0;

static void expect(bool condition, const char* name)
{
    if (!condition)
    {
        std::printf("FAIL: %s\n", name);
        ++failures;
    }
    else
    {
        std::printf("PASS: %s\n", name);
    }
}

int main()
{
    std::array<std::uint8_t, 32> key{};
    std::array<std::uint8_t, 12> nonce{};
    for (std::size_t i = 0; i < key.size(); ++i)
        key[i] = static_cast<std::uint8_t>(i + 1);
    for (std::size_t i = 0; i < nonce.size(); ++i)
        nonce[i] = static_cast<std::uint8_t>(i + 11);

    ST_CRYPTO_PARAMS params{};
    params.key = key.data();
    params.key_len = static_cast<std::uint32_t>(key.size());
    params.iv = nonce.data();
    params.iv_len = static_cast<std::uint32_t>(nonce.size());

    constexpr char message[] = "ShouTech ERP enterprise backup payload";
    constexpr std::size_t messageSize = sizeof(message) - 1;
    std::array<std::uint8_t, messageSize> ciphertext{};
    std::array<std::uint8_t, 16> tag{};
    std::uint32_t ciphertextLen = 0;

    auto result = ST_EncryptAES256GCM(
        &params,
        reinterpret_cast<const std::uint8_t*>(message),
        static_cast<std::uint32_t>(messageSize),
        ciphertext.data(),
        static_cast<std::uint32_t>(ciphertext.size()),
        &ciphertextLen,
        tag.data());
    expect(result == status::ok, "AES-256-GCM encrypt");
    expect(ciphertextLen == messageSize, "ciphertext length");

    std::array<std::uint8_t, messageSize> recovered{};
    std::uint32_t recoveredLen = 0;
    result = ST_DecryptAES256GCM(
        &params,
        ciphertext.data(),
        ciphertextLen,
        tag.data(),
        recovered.data(),
        static_cast<std::uint32_t>(recovered.size()),
        &recoveredLen);
    expect(result == status::ok, "AES-256-GCM decrypt");
    expect(
        recoveredLen == messageSize &&
        std::memcmp(recovered.data(), message, messageSize) == 0,
        "AES-256-GCM roundtrip");

    tag[0] ^= 0xFF;
    result = ST_DecryptAES256GCM(
        &params,
        ciphertext.data(),
        ciphertextLen,
        tag.data(),
        recovered.data(),
        static_cast<std::uint32_t>(recovered.size()),
        &recoveredLen);
    expect(result == status::crypto_auth_tag_failed, "reject modified authentication tag");

    auto invalidParams = params;
    invalidParams.key_len = 0;
    result = ST_EncryptAES256GCM(
        &invalidParams,
        reinterpret_cast<const std::uint8_t*>(message),
        static_cast<std::uint32_t>(messageSize),
        ciphertext.data(),
        static_cast<std::uint32_t>(ciphertext.size()),
        &ciphertextLen,
        tag.data());
    expect(result == status::crypto_invalid_key, "reject invalid AES key length");

    std::printf("Failures: %d\n", failures);
    return failures == 0 ? 0 : 1;
}
