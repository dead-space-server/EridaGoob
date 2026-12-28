// SPDX-FileCopyrightText: 2026 Lytheriia
//
// SPDX-License-Identifier: AGPL-3.0-or-later

namespace Content.Shared.Atmos.EntitySystems;

public abstract partial class SharedGasTileOverlaySystem
{
    public readonly partial struct GasOverlayData
    {
        // Fire uses states 0–3. Store haze in the upper six bits to keep the same chunk size.
        private const int MaxHeat = 63;

        [ViewVariables]
        public byte FireState => (byte) (_fireAndHeat & 3);

        public float HeatHaze => (_fireAndHeat >> 2) / (float) MaxHeat;

        public GasOverlayData(byte fireState, byte[] opacity, float kelvin) : this(fireState, opacity)
        {
            if (!(kelvin > 340f))
                return;

            var heat = MathF.Round(MathF.Min((kelvin - 340f) / (900f - 340f), 1f) * MaxHeat);
            _fireAndHeat = (byte) ((fireState & 3) | ((int) heat << 2));
        }

        public bool SameFireAndHeat(in GasOverlayData other) => _fireAndHeat == other._fireAndHeat;
    }
}
