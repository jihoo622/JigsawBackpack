using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEngine;

namespace Tests.Relayout
{
    public sealed class QuestRuleTests
    {
        GameObject host;
        PuzzleInventoryService service;

        [SetUp]
        public void SetUp()
        {
            host = new GameObject("QuestRuleTestService") { hideFlags = HideFlags.HideAndDontSave };
            service = host.AddComponent<PuzzleInventoryService>();
            R.Call(service, "UseStockSeed", 12345);
            R.Call(service, "Initialize");
        }

        [TearDown]
        public void TearDown()
        {
            if (host != null)
            {
                UnityEngine.Object.DestroyImmediate(host);
            }
        }

        static bool TryFindPlacementSlot(PuzzleInventory _wagon, object _def,
            out Vector2Int _grabbedCell, out Vector2Int _targetCell)
        {
            var cells = R.List(_def, "Cells").Cast<Vector2Int>().ToList();
            _grabbedCell = cells[0];
            for (int y = 0; y < _wagon.Height; y++)
            {
                for (int x = 0; x < _wagon.Width; x++)
                {
                    var cell = new Vector2Int(x, y);
                    if (R.Call<bool>(_wagon, "CanPlaceAt", _def, _grabbedCell, cell, 0))
                    {
                        _targetCell = cell;
                        return true;
                    }
                }
            }
            _targetCell = default;
            return false;
        }

        static void ClearBlockingModals(PuzzleInventoryService _service)
        {
            if (_service.IsBillDue)
            {
                Assert.IsTrue(R.Call<bool>(_service, "PayCurrentBill"), "Failed to pay due debt bill during test travel");
            }
            if (R.Get<bool>(_service, "HasPendingWagonRewardChoice"))
            {
                R.Call(_service, "SkipWagonReward");
            }
        }

        static void TravelToCity(PuzzleInventoryService _service, string _targetCityId)
        {
            // 전장의 안개 아래에서는 미방문 경유 노선이 아직 비공개이므로, 테스트 이동은 전체 그래프 최단 경로로 1홉씩 이동한다.
            var path = PuzzleRoutePlanner.FindFastestPath(TableManager.Instance, _service.CurrentCityId, _targetCityId);
            Assert.IsNotNull(path, $"No path from {_service.CurrentCityId} to {_targetCityId}");
            for (int i = 1; i < path.Count; i++)
            {
                ClearBlockingModals(_service);
                string nextCity = path[i];
                var travelResult = R.Call(_service, "Travel", nextCity);
                Assert.IsTrue(R.Get<bool>(travelResult, "IsSuccess"),
                    $"Travel to {nextCity} failed: {R.Get(travelResult, "Failure")}");
            }
            ClearBlockingModals(_service);
            Assert.AreEqual(_targetCityId, _service.CurrentCityId);
        }

        [Test]
        public void AcceptAtChosenPlacement_ChargesDepositAndMatchesAutoPlacementState()
        {
            GameObject autoHost = null;
            try
            {
                int chosenSeed = 12345;
                for (int seed = 100; seed < 200; seed++)
                {
                    var probeGo = new GameObject("Probe") { hideFlags = HideFlags.HideAndDontSave };
                    var probe = probeGo.AddComponent<PuzzleInventoryService>();
                    R.Call(probe, "UseStockSeed", seed);
                    R.Call(probe, "Initialize");
                    var defs = R.List(probe, "ItemDefinitions");
                    var offers = R.List(probe, "QuestOffers");
                    bool hasFresh = offers.Any(_o =>
                    {
                        string pid = R.Get<string>(_o, "PieceId");
                        var def = defs.FirstOrDefault(_d => R.Get<string>(_d, "Id") == pid);
                        return def != null && R.Get<int>(def, "ShelfLifeHours") > 0;
                    });
                    UnityEngine.Object.DestroyImmediate(probeGo);
                    if (hasFresh)
                    {
                        chosenSeed = seed;
                        break;
                    }
                }

                UnityEngine.Object.DestroyImmediate(host);
                host = new GameObject("QuestRuleTestService") { hideFlags = HideFlags.HideAndDontSave };
                service = host.AddComponent<PuzzleInventoryService>();
                R.Call(service, "UseStockSeed", chosenSeed);
                R.Call(service, "Initialize");
                R.Set(service, "Funds", 5000L);

                autoHost = new GameObject("AutoQuestTestService") { hideFlags = HideFlags.HideAndDontSave };
                var autoHostService = autoHost.AddComponent<PuzzleInventoryService>();
                R.Call(autoHostService, "UseStockSeed", chosenSeed);
                R.Call(autoHostService, "Initialize");
                R.Set(autoHostService, "Funds", 5000L);

                var itemDefs = R.List(service, "ItemDefinitions");
                var questOffers = R.List(service, "QuestOffers");
                var offer = questOffers.FirstOrDefault(_o =>
                {
                    string pid = R.Get<string>(_o, "PieceId");
                    var def = itemDefs.FirstOrDefault(_d => R.Get<string>(_d, "Id") == pid);
                    return def != null && R.Get<int>(def, "ShelfLifeHours") > 0;
                }) ?? questOffers[0];

                string offerPieceId = R.Get<string>(offer, "PieceId");
                string offerTarget = R.Get<string>(offer, "TargetCityId");
                long offerDeposit = R.Get<long>(offer, "Deposit");

                var autoOffer = R.List(autoHostService, "QuestOffers")
                    .First(_o => R.Get<string>(_o, "PieceId") == offerPieceId && R.Get<string>(_o, "TargetCityId") == offerTarget);

                var definition = itemDefs.First(_d => R.Get<string>(_d, "Id") == offerPieceId);
                Assert.IsTrue(TryFindPlacementSlot(service.Train, definition, out var grabbedCell, out var targetCell));

                long fundsBefore = service.Funds;
                var acceptResult = R.Call(service, "TryAcceptQuestAt", offer, service.Train, grabbedCell, targetCell, 0);
                Assert.AreEqual("None", acceptResult.ToString());
                Assert.AreEqual(fundsBefore - offerDeposit, service.Funds);

                var autoAcceptResult = R.Call(autoHostService, "TryAcceptQuest", autoOffer);
                Assert.AreEqual("None", autoAcceptResult.ToString());

                var quest = R.List(service, "Quests").Single();
                var autoQuest = R.List(autoHostService, "Quests").Single();
                int cargoId = R.Get<int>(quest, "CargoInstanceId");
                int autoCargoId = R.Get<int>(autoQuest, "CargoInstanceId");

                var cargo = R.List(service.Train, "Placements").Single(_p => R.Get<int>(_p, "InstanceId") == cargoId);
                var autoCargo = R.List(autoHostService.Train, "Placements").Single(_p => R.Get<int>(_p, "InstanceId") == autoCargoId);

                var pose = R.Get<PuzzlePose>(cargo, "Pose");
                var occupied = pose.Cells.Select(_c => _c.Position).ToArray();
                CollectionAssert.Contains(occupied, targetCell);
                Assert.GreaterOrEqual(R.Get<long>(cargo, "OwnedHours"), 0L);
                Assert.AreEqual(Convert.ToDouble(R.Get(autoCargo, "FreshnessPercent")),
                    Convert.ToDouble(R.Get(cargo, "FreshnessPercent")), 0.001);
                Assert.AreEqual(R.Get<long>(autoCargo, "OwnedHours"), R.Get<long>(cargo, "OwnedHours"));
                Assert.AreEqual(Convert.ToDecimal(R.Get(autoCargo, "ActualValue")),
                    Convert.ToDecimal(R.Get(cargo, "ActualValue")));
            }
            finally
            {
                if (autoHost != null)
                {
                    UnityEngine.Object.DestroyImmediate(autoHost);
                }
            }
        }

        [Test]
        public void ArrivalDoesNotAutoComplete_DropCompletesWithPayoutAndXp_NoDoublePayout()
        {
            R.Set(service, "Funds", 5000L);
            var offer = R.List(service, "QuestOffers")[0];
            string pieceId = R.Get<string>(offer, "PieceId");
            var definition = R.List(service, "ItemDefinitions").First(_d => R.Get<string>(_d, "Id") == pieceId);
            Assert.IsTrue(TryFindPlacementSlot(service.Train, definition, out var grabbedCell, out var targetCell));

            var acceptResult = R.Call(service, "TryAcceptQuestAt", offer, service.Train, grabbedCell, targetCell, 0);
            Assert.AreEqual("None", acceptResult.ToString());

            var quest = R.List(service, "Quests").Single();
            string targetCityId = R.Get<string>(quest, "TargetCityId");
            string profTag = R.Get<string>(quest, "ProficiencyTag");
            long profXp = R.Get<long>(quest, "ProficiencyXp");
            long reward = R.Get<long>(quest, "Reward");
            long deposit = R.Get<long>(quest, "Deposit");
            int cargoId = R.Get<int>(quest, "CargoInstanceId");
            long xpBefore = R.Call<long>(service, "ProficiencyXp", profTag);

            TravelToCity(service, targetCityId);

            // Arrival must NOT auto-complete
            Assert.AreEqual("Active", R.Get(quest, "State").ToString());
            var cargo = R.List(service.Train, "Placements").FirstOrDefault(_p => R.Get<int>(_p, "InstanceId") == cargoId);
            Assert.IsNotNull(cargo, "Quest cargo should still be on the train after arrival");

            long fundsBeforeDrop = service.Funds;
            decimal roundedValue = Math.Round(R.Get<decimal>(cargo, "FreshnessAdjustedValue"), MidpointRounding.AwayFromZero);
            long expectedCargoValue = roundedValue > 0 ? (long)roundedValue : 0;
            long expectedPayout = reward + expectedCargoValue + deposit;

            Assert.IsTrue(R.CallOutString(service, "TryCompleteQuestWithCargo", cargo, out string failReason), failReason);
            Assert.AreEqual("Completed", R.Get(quest, "State").ToString());
            Assert.AreEqual(fundsBeforeDrop + expectedPayout, service.Funds);
            Assert.AreEqual(xpBefore + profXp, R.Call<long>(service, "ProficiencyXp", profTag));
            Assert.IsFalse(R.List(service.Train, "Placements").Any(_p => R.Get<int>(_p, "InstanceId") == cargoId));

            // No double payout
            long fundsAfterComplete = service.Funds;
            Assert.IsFalse(R.CallOutString(service, "TryCompleteQuestWithCargo", cargo, out _));
            Assert.IsFalse(R.CallOutString(service, "TryCompleteQuest", quest, out _));
            Assert.AreEqual(fundsAfterComplete, service.Funds);
        }

        [Test]
        public void WagonQuestDrop_GrantsWagonWithoutLevelUp_OnlyOnce()
        {
            var existing = R.List(service, "QuestOffers")[0];
            var offer = Activator.CreateInstance(existing.GetType(),
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic,
                null, new object[]
                {
                    "courier.wagon4", R.Get<string>(existing, "PieceId"), service.CurrentCityId,
                    service.CurrentCityId, "penalty.deposit", 0L, 0L, 0L, 72L,
                    R.Get<string>(existing, "ProficiencyTag"), 0L, "questReward.4"
                }, null);
            ((System.Collections.IList)R.Get(service, "questOffers")).Add(offer);
            int before = service.TrainWagons.Count;
            Assert.Less(before, R.Get<int>(service, "MaxWagonCount"));
            Assert.AreEqual("None", R.Call(service, "TryAcceptQuest", offer).ToString());
            var quest = R.List(service, "Quests").Single();
            int cargoId = R.Get<int>(quest, "CargoInstanceId");
            var cargo = service.TrainWagons.SelectMany(_w => R.List(_w, "Placements"))
                .Single(_p => R.Get<int>(_p, "InstanceId") == cargoId);

            Assert.IsTrue(R.CallOutString(service, "TryCompleteQuestWithCargo", cargo, out string failure), failure);
            Assert.AreEqual(before + 1, service.TrainWagons.Count);
            Assert.IsTrue(R.Get<bool>(quest, "RewardWagonReceived"));
            Assert.AreEqual("questReward.4", R.Get<string>(R.Get(service.TrainWagons.Last(), "WagonProduct"), "id"));
            Assert.IsFalse(R.CallOutString(service, "TryCompleteQuest", quest, out _));
            Assert.AreEqual(before + 1, service.TrainWagons.Count);
        }

        [Test]
        public void WrongCityAndNonQuestCargo_AreRejected()
        {
            R.Set(service, "Funds", 5000L);
            var offer = R.List(service, "QuestOffers")[0];
            string pieceId = R.Get<string>(offer, "PieceId");
            var definition = R.List(service, "ItemDefinitions").First(_d => R.Get<string>(_d, "Id") == pieceId);
            Assert.IsTrue(TryFindPlacementSlot(service.Train, definition, out var grabbedCell, out var targetCell));

            Assert.AreEqual("None",
                R.Call(service, "TryAcceptQuestAt", offer, service.Train, grabbedCell, targetCell, 0).ToString());

            var quest = R.List(service, "Quests").Single();
            int cargoId = R.Get<int>(quest, "CargoInstanceId");
            string targetCityId = R.Get<string>(quest, "TargetCityId");
            var placements = R.List(service.Train, "Placements");
            var questCargo = placements.Single(_p => R.Get<int>(_p, "InstanceId") == cargoId);
            var nonQuestCargo = placements.First(_p => R.Get<int>(_p, "InstanceId") != cargoId);

            // Wrong city
            Assert.AreNotEqual(targetCityId, service.CurrentCityId);
            Assert.IsFalse(R.CallOutString(service, "TryCompleteQuestWithCargo", questCargo, out string wrongCityReason));
            Assert.IsFalse(string.IsNullOrEmpty(wrongCityReason));
            Assert.AreEqual("Active", R.Get(quest, "State").ToString());

            // Non-quest cargo rejected at target city
            TravelToCity(service, targetCityId);
            Assert.IsFalse(R.CallOutString(service, "TryCompleteQuestWithCargo", nonQuestCargo, out string nonQuestReason));
            Assert.IsFalse(string.IsNullOrEmpty(nonQuestReason));
            Assert.AreEqual("Active", R.Get(quest, "State").ToString());
        }

        [Test]
        public void FinalSettlement_CompletesQuestsAlreadyAtTarget()
        {
            // 로그라이크 빚 상환 규칙: 시작 보너스 선택 후 의뢰 수락 → 목적지 도착 → 4턴 청구 납부 후에도 의뢰가 인도 완료 가능하며,
            // 원금 전액 조기 상환으로 런을 승리 종료할 수 있다.
            R.Set(service, "Funds", 5000L);
            ClearBlockingModals(service);

            var offers = R.List(service, "QuestOffers");
            object offer = offers[0];
            string pieceId = R.Get<string>(offer, "PieceId");
            var definition = R.List(service, "ItemDefinitions").First(_d => R.Get<string>(_d, "Id") == pieceId);
            Assert.IsTrue(TryFindPlacementSlot(service.Train, definition, out var grabbedCell, out var targetCell));
            Assert.AreEqual("None",
                R.Call(service, "TryAcceptQuestAt", offer, service.Train, grabbedCell, targetCell, 0).ToString());

            var quest = R.List(service, "Quests").Single();
            string targetCityId = R.Get<string>(quest, "TargetCityId");
            int cargoId = R.Get<int>(quest, "CargoInstanceId");

            TravelToCity(service, targetCityId);
            Assert.AreEqual("Active", R.Get(quest, "State").ToString());

            // 목적지 도착 후 의뢰 화물 인도 완료
            var cargo = R.List(service.Train, "Placements").Single(_p => R.Get<int>(_p, "InstanceId") == cargoId);
            Assert.IsTrue(R.CallOutString(service, "TryCompleteQuestWithCargo", cargo, out string failReason), failReason);
            Assert.AreEqual("Completed", R.Get(quest, "State").ToString());

            // 남은 원금 전액 상환 시 즉시 승리
            Assert.IsTrue(R.Call<bool>(service, "RepayPrincipalEarly", service.RemainingPrincipal));
            Assert.AreEqual(PuzzleRunStatus.Won, service.RunStatus);
        }
    }
}
