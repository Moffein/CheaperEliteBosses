using BepInEx;
using BepInEx.Configuration;
using Mono.Cecil.Cil;
using MonoMod.Cil;
using R2API;
using R2API.Utils;
using RoR2;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Security;
using System.Security.Permissions;
using UnityEngine;

[module: UnverifiableCode]
[assembly: SecurityPermission(SecurityAction.RequestMinimum, SkipVerification = true)]
namespace CheaperEliteBosses
{
    [BepInDependency(R2API.R2API.PluginGUID)]
    [BepInDependency(R2API.EliteAPI.PluginGUID)]
    [NetworkCompatibility(CompatibilityLevel.NoNeedForSync, VersionStrictness.DifferentModVersionsAreOk)]
    [BepInPlugin("com.Moffein.CheaperEliteBosses", "CheaperEliteBosses", "1.0.0")]
    public class CheaperEliteBossesPlugin : BaseUnityPlugin
    {
        public static Dictionary<SpawnCard, CharacterBody> cardToBody = new Dictionary<SpawnCard, CharacterBody>();

        public static ConfigEntry<float> reductionCoefficient;

        private void Awake()
        {
            reductionCoefficient = base.Config.Bind<float>(new ConfigDefinition("Settings", "Reduction Coefficient"), 1f, new ConfigDescription("0 = Vanilla, 1 = Health Multiplier and Cost Multiplier are the same."));
            IL.RoR2.CombatDirector.PrepareNewMonsterWave += CombatDirector_PrepareNewMonsterWave;
            IL.RoR2.CombatDirector.AttemptSpawnOnTarget += CombatDirector_AttemptSpawnOnTarget;
        }

        private void CombatDirector_AttemptSpawnOnTarget(ILContext il)
        {
            bool matched = false;
            ILCursor c = new ILCursor(il);
            if (c.TryGotoNext(MoveType.After,
                x => x.MatchLdfld<CombatDirector.EliteTierDef>("costMultiplier")))
            {
                c.Emit(OpCodes.Ldarg_0);//CombatDirector
                c.EmitDelegate<Func<float, CombatDirector, float>>((cost, self) =>
                {
                    return ReduceCost(cost, self, self.currentActiveEliteTier);
                });

                if (c.TryGotoNext(MoveType.After, x => x.MatchLdfld<CombatDirector.EliteTierDef>("costMultiplier")))
                {
                    c.Emit(OpCodes.Ldarg_0);//CombatDirector
                    c.EmitDelegate<Func<float, CombatDirector, float>>((cost, self) =>
                    {
                        return ReduceCost(cost, self, self.currentActiveEliteTier);
                    });
                    matched = true;
                }
            }

            if (!matched)
            {
                Debug.LogError("CheaperEliteBosses: CombatDirector_AttemptSpawnOnTarget IL hook failed.");
            }
        }

        private void CombatDirector_PrepareNewMonsterWave(MonoMod.Cil.ILContext il)
        {
            bool matched = false;
            int eliteTierLoc = -1;
            ILCursor c = new ILCursor(il);
            if (c.TryGotoNext(x => x.MatchLdloc(out eliteTierLoc), x => x.MatchLdfld<CombatDirector.EliteTierDef>("costMultiplier")))
            {
                c = new ILCursor(il);
                if (eliteTierLoc >= 0 && c.TryGotoNext(MoveType.After, x => x.MatchLdfld<CombatDirector>("eliteBias"), x => x.MatchMul()))
                {
                    c.Emit(OpCodes.Ldarg_0);//CombatDirector
                    c.Emit(OpCodes.Ldloc, eliteTierLoc);//EliteTierDef
                    c.EmitDelegate<Func<float, CombatDirector, CombatDirector.EliteTierDef, float>>((cost, self, elite) =>
                    {
                        return ReduceCost(cost, self, elite);
                    });
                    matched = true;
                }
            }

            
            if (!matched)
            {
                Debug.LogError("CheaperEliteBosses: CombatDirector_PrepareNewMonsterWave IL hook failed.");
            }
        }

        public static float ReduceCost(float cost, CombatDirector self, CombatDirector.EliteTierDef elite)
        {
            if (self.currentMonsterCard != null && elite != null)
            {
                //Cache spawncard so this lookup only needs to be done once
                CharacterBody body = null;
                SpawnCard card = self.currentMonsterCard.GetSpawnCard();
                if (card != null && !cardToBody.TryGetValue(card, out body) && card.prefab)
                {
                    CharacterMaster cm = card.prefab.GetComponent<CharacterMaster>();
                    if (cm && cm.bodyPrefab)
                    {
                        body = cm.bodyPrefab.GetComponent<CharacterBody>();
                        cardToBody.Add(card, body);
                    }
                    else
                    {
                        cardToBody.Add(card, null);
                    }
                }

                //Actual elite cost reduction logic
                if (body && body.isChampion && elite.eliteTypes.Length > 0)
                {
                    float avgHp = -1f;

                    if (elite.availableDefs.Count > 0)
                    {
                        float sum = 0f;
                        int count = 0;
                        foreach (var ed in elite.availableDefs)
                        {
                            if (ed == null) continue;
                            sum += ed.healthBoostCoefficient;
                            count++;
                        }
                        if (count > 0)
                        {
                            avgHp = sum / count;
                        }
                    }

                    if (avgHp > 0f)
                    {
                        float diff = elite.costMultiplier - avgHp;
                        float scaledCostMultiplier = Mathf.Max(elite.costMultiplier - diff * reductionCoefficient.Value, 0.01f);  //prevent 0 or negative cost
                        return cost * scaledCostMultiplier / elite.costMultiplier;
                    }
                }
            }
            return cost;
        }
    }
}