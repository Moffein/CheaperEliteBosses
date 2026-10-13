using BepInEx;
using System;
using System.Security.Permissions;
using System.Security;
using MonoMod.Cil;
using RoR2;
using UnityEngine;
using Mono.Cecil.Cil;
using EntityStates.AffixVoid;
using System.Collections.Generic;
using System.Linq;
using BepInEx.Configuration;

[module: UnverifiableCode]
[assembly: SecurityPermission(SecurityAction.RequestMinimum, SkipVerification = true)]
namespace CheaperEliteBosses
{
    [BepInPlugin("com.Moffein.CheaperEliteBosses", "CheaperEliteBosses", "1.0.1")]
    public class CheaperEliteBossesPlugin : BaseUnityPlugin
    {
        public static Dictionary<SpawnCard, CharacterBody> cardToBody = new Dictionary<SpawnCard, CharacterBody>();
        public static Dictionary<CombatDirector.EliteTierDef, float> averageHealthMultipliers = new Dictionary<CombatDirector.EliteTierDef, float>();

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

            if (c.TryGotoNext(MoveType.After, x=>x.MatchCall<CombatDirector>("GetNextActiveEliteMultiplier")))
            {
                c.Emit(OpCodes.Ldarg_0);//CombatDirector
                c.EmitDelegate<Func<float, CombatDirector, float>>(ReduceCostMult);

                if (c.TryGotoNext(MoveType.After, x => x.MatchCall<CombatDirector>("GetNextActiveEliteMultiplier")))
                {
                    c.Emit(OpCodes.Ldarg_0);//CombatDirector
                    c.EmitDelegate<Func<float, CombatDirector, float>>(ReduceCostMult);
                    if (c.TryGotoNext(MoveType.After, x => x.MatchCall<CombatDirector>("GetNextActiveEliteMultiplier")))
                    {
                        c.Emit(OpCodes.Ldarg_0);//CombatDirector
                        c.EmitDelegate<Func<float, CombatDirector, float>>(ReduceCostMult);

                        matched = true;
                    }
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
                        return cost * ReduceCostMult(1f, self, elite);
                    });
                    matched = true;
                }
            }

            if (!matched)
            {
                Debug.LogError("CheaperEliteBosses: CombatDirector_PrepareNewMonsterWave IL hook failed.");
            }
        }

        public static float ReduceCostMult(float costMult, CombatDirector self)
        {
            return ReduceCostMult(costMult, self, self.currentActiveEliteTier);
        }

        public static float ReduceCostMult(float costMult, CombatDirector self, CombatDirector.EliteTierDef elite)
        {
            if (self.currentMonsterCard != null)
            {
                //Cache spawncard so this lookup only needs to be done once
                SpawnCard card = self.currentMonsterCard.GetSpawnCard();
                CharacterBody body = CacheSpawnCard(card);

                //Actual elite cost reduction logic
                if (body && body.isChampion && elite.eliteTypes.Length > 0)
                {
                    float avgHp = -1f;
                    if (!averageHealthMultipliers.TryGetValue(elite, out avgHp))
                    {
                        int emptyCount = 0;
                        float sum = 0f;
                        foreach (EliteDef ed in elite.eliteTypes)
                        {
                            if (!ed)
                            {
                                emptyCount++;
                                continue;
                            }
                            sum += ed.healthBoostCoefficient;
                        }
                        int totalElites = elite.eliteTypes.Length - emptyCount;

                        if (totalElites > 0)
                        {
                            avgHp = sum / totalElites;
                            averageHealthMultipliers.Add(elite, avgHp);
                        }
                    }

                    if (avgHp > 0f)
                    {
                        float diff = elite.costMultiplier - avgHp;
                        float scaledCostMultiplier = Mathf.Max(elite.costMultiplier - diff * reductionCoefficient.Value, 0.1f);  //prevent 0 or negative cost
                        return costMult * scaledCostMultiplier / elite.costMultiplier;
                    }
                }
            }
            return costMult;
        }

        private static CharacterBody CacheSpawnCard(SpawnCard card)
        {
            //Cache spawncard so this lookup only needs to be done once
            CharacterBody body = null;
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
            return body;
        }
    }
}

namespace R2API.Utils
{
    [AttributeUsage(AttributeTargets.Assembly)]
    public class ManualNetworkRegistrationAttribute : Attribute
    {
    }
}
