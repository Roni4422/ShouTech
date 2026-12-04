#include "sec.h"

#include <cstdint>
#include <cstdio>

using shoutech::security::status;

int main()
{
    const std::uint8_t forgedPayload[] = {
        0x53, 0x54, 0x4C, 0x43, 0x01, 0x00, 0x00, 0x00,
        0x50, 0x52, 0x4F, 0x46, 0x45, 0x53, 0x53, 0x49
    };

    const auto result = ST_InitializeSimple(
        forgedPayload, static_cast<std::uint32_t>(sizeof(forgedPayload)));

    if (result == status::ok || ST_IsInitialized() || ST_IsLicenseValid()) {
        std::fprintf(stderr, "Unverified license payload was accepted.\n");
        return 1;
    }

    std::printf("PASS: unverified license payload rejected (status 0x%08X)\n",
        static_cast<unsigned int>(result));

    if (ST_IsDonglePresent()) {
        std::fprintf(stderr, "Unprovisioned dongle interface reported a device.\n");
        return 1;
    }

    std::uint8_t challenge[16]{};
    std::uint8_t response[32]{};
    std::uint32_t responseLen = 99;
    const auto challengeStatus = ST_ChallengeDongle(
        challenge, static_cast<std::uint32_t>(sizeof(challenge)),
        response, static_cast<std::uint32_t>(sizeof(response)), &responseLen);
    if (challengeStatus != status::not_implemented || responseLen != 0) {
        std::fprintf(stderr, "Unprovisioned dongle challenge did not fail closed.\n");
        return 1;
    }

    std::printf("PASS: unprovisioned dongle reports absent and refuses challenge\n");
    return 0;
}
