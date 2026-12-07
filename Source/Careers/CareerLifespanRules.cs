using System;
using System.Collections.Generic;
using UnityEngine;

namespace NewEra2.Careers
{
    /// <summary>
    /// Plan 2.3 Species Lifespan Overrides (Orc -> 55, Elf -> 300, open to custom species registration)
    /// and Continuous Longevity Career Slow-Burn Suppression curve.
    /// </summary>
    public sealed class CareerLifespanRules
    {
        public const float DefaultOrcLifespan = 55f;
        public const float DefaultElfLifespan = 300f;
        public const float ReferenceHumanLifespan = 70f;
        public const float MinSlowdownFactor = 0.16f;
        public const float MaxShortLivedFactor = 1.12f;

        private readonly Dictionary<string, float> _speciesLifespanOverrides =
            new Dictionary<string, float>(StringComparer.Ordinal);

        public IReadOnlyDictionary<string, float> Overrides => _speciesLifespanOverrides;

        public void InitDefaults()
        {
            RegisterSpeciesLifespan("orc", DefaultOrcLifespan);
            RegisterSpeciesLifespan("elf", DefaultElfLifespan);
        }

        public void RegisterSpeciesLifespan(string speciesId, float baseLifespan)
        {
            if (string.IsNullOrWhiteSpace(speciesId) || baseLifespan <= 0f) return;
            _speciesLifespanOverrides[speciesId] = baseLifespan;
        }

        /// <summary>
        /// Applies registered base lifespan overrides to WorldBox ActorAsset.genome_parts
        /// so newly generated Subspecies chromosomes inherit the calibrated lifespan (Orc 55, Elf 300).
        /// </summary>
        public void ApplyToVanillaActorAssets()
        {
            if (AssetManager.actor_library == null) return;

            foreach (var pair in _speciesLifespanOverrides)
            {
                var asset = AssetManager.actor_library.get(pair.Key);
                if (asset?.genome_parts == null) continue;

                var keyProbe = new GenomePart("lifespan", 0f);
                asset.genome_parts.Remove(keyProbe);
                asset.genome_parts.Add(new GenomePart("lifespan", pair.Value));
                asset._cached_overview_stats = null;
            }
        }

        public float GetSpeciesBaseLifespan(Actor actor)
        {
            if (actor == null || actor.isRekt()) return ReferenceHumanLifespan;

            float speciesLifespan = 0f;
            if (actor.asset != null)
            {
                if (_speciesLifespanOverrides.TryGetValue(actor.asset.id, out float ov))
                {
                    speciesLifespan = ov;
                }
                else
                {
                    if (actor.asset.genome_parts != null
                        && actor.asset.genome_parts.TryGetValue(new GenomePart("lifespan", 0f), out var gp)
                        && gp.value > 0f)
                    {
                        speciesLifespan += gp.value;
                    }
                    if (actor.asset.base_stats != null && actor.asset.base_stats["lifespan"] > 0f)
                    {
                        speciesLifespan += actor.asset.base_stats["lifespan"];
                    }
                }
            }

            if (actor.subspecies != null && !actor.subspecies.isRekt())
            {
                float subLifespan = actor.subspecies.base_stats["lifespan"];
                if (speciesLifespan <= 0f)
                {
                    speciesLifespan = subLifespan;
                }
                else
                {
                    // Account for deliberate subspecies longevity mutations / gene-editing without letting
                    // minor random golden-locus variance shift baseline human (70) off 1.00x pace.
                    float defaultTraitBonus = actor.asset?.default_subspecies_traits != null
                        && actor.asset.default_subspecies_traits.Contains("long_lifespan")
                        ? 100f
                        : 0f;
                    float editedExcess = subLifespan - (speciesLifespan + defaultTraitBonus);
                    if (editedExcess >= 95f)
                    {
                        speciesLifespan += editedExcess;
                    }
                }
            }

            return speciesLifespan > 5f ? speciesLifespan : ReferenceHumanLifespan;
        }

        /// <summary>
        /// Computes the global career slow-burn factor applied uniformly to:
        /// 1. Annual career proficiency gain;
        /// 2. Annual probabilistic permanent attribute growth chance;
        /// 3. Effective tenure accumulation toward the 4-rank promotion thresholds.
        /// Long-lived species (e.g. Dwarves 220, Elves 300+) receive < 1.0x slow-burn suppression.
        /// </summary>
        public float ComputeSlowdownFactor(Actor actor)
        {
            if (actor == null || actor.isRekt()) return 1f;
            float baseLifespan = GetSpeciesBaseLifespan(actor);
            bool immortal = actor.hasTrait("immortal");
            return ComputeSlowdownFromLifespan(baseLifespan, immortal);
        }

        public static float ComputeSlowdownFromLifespan(float baseLifespan, bool isImmortal = false)
        {
            float effectiveLifespan = isImmortal ? Mathf.Max(baseLifespan, 500f) : Mathf.Max(30f, baseLifespan);
            if (Mathf.Abs(effectiveLifespan - ReferenceHumanLifespan) < 0.5f)
                return 1.0f;

            if (effectiveLifespan < ReferenceHumanLifespan)
            {
                return Mathf.Clamp(
                    Mathf.Pow(ReferenceHumanLifespan / effectiveLifespan, 0.35f),
                    1.0f,
                    MaxShortLivedFactor);
            }

            return Mathf.Clamp(
                Mathf.Pow(ReferenceHumanLifespan / effectiveLifespan, 0.78f),
                MinSlowdownFactor,
                1.0f);
        }
    }
}
