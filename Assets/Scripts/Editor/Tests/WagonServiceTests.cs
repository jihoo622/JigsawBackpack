using System.Linq;
using NUnit.Framework;
using UnityEngine;

namespace Tests.Relayout
{
    public sealed class WagonServiceTests
    {
        GameObject host;
        PuzzleInventoryService service;

        [SetUp]
        public void SetUp()
        {
            host = new GameObject("WagonTestService") { hideFlags = HideFlags.HideAndDontSave };
            service = host.AddComponent<PuzzleInventoryService>();
            R.Call(service, "UseStockSeed", 12345);
            R.Call(service, "Initialize");
            // 런 생성(피벗 4단계)으로 시작 역은 시장만 있는 일반역이다. 화차 상품을 다루려면 화차고역으로 이동한다.
            TravelToWagonShopStation();
            R.Set(service, "Funds", 5000L);
        }

        void TravelToWagonShopStation()
        {
            var stationTypes = R.Get<System.Collections.Generic.IReadOnlyDictionary<string, string>>(
                service, "RunStationTypeOf");
            var wagonShopTypeIds = TableManager.Instance.RunStationTypes
                .Where(_type => _type != null && _type.wagonShopStock)
                .Select(_type => _type.id)
                .ToHashSet(System.StringComparer.Ordinal);
            string target = stationTypes.First(_pair => wagonShopTypeIds.Contains(_pair.Value)).Key;
            var result = R.Call(service, "Travel", target);
            Assert.AreEqual("None", R.Get(result, "Failure").ToString(),
                $"화차고역({target})으로 이동하지 못했습니다.");
        }

        [TearDown]
        public void TearDown()
        {
            if (host != null)
            {
                UnityEngine.Object.DestroyImmediate(host);
            }
        }

        [Test]
        public void PurchaseThenMove_KeepsTrainConsistent()
        {
            var products = R.List(service, "WagonProductsHere");
            Assert.GreaterOrEqual(products.Count, 1, "Expected at least one wagon product in starting city");
            var product = products[0];
            string productId = R.Get<string>(product, "id");
            long productPrice = R.Get<long>(product, "price");

            int initialCount = service.WagonCount;
            var originalFirst = service.TrainWagons[0];
            long fundsBefore = service.Funds;

            Assert.IsTrue(R.CallOutString(service, "TryPurchaseWagon", productId, out string failReason), failReason);
            Assert.AreEqual(initialCount + 1, service.WagonCount);
            Assert.AreEqual(fundsBefore - productPrice, service.Funds);

            int newIndex = service.WagonCount - 1;
            var purchased = service.TrainWagons[newIndex];
            Assert.AreNotSame(originalFirst, purchased);

            // Select original first wagon, then move purchased wagon to index 0
            Assert.IsTrue(R.Call<bool>(service, "SelectWagon", 0));
            Assert.AreSame(originalFirst, service.Train);

            Assert.IsTrue(R.Call<bool>(service, "TryMoveWagon", newIndex, 0));
            Assert.AreSame(purchased, service.TrainWagons[0]);
            Assert.AreSame(originalFirst, service.TrainWagons[1]);
            // CurrentWagonIndex must follow the previously selected wagon
            Assert.AreSame(originalFirst, service.Train);
            Assert.AreEqual(1, service.CurrentWagonIndex);
        }

        [Test]
        public void TryMoveWagon_RejectsInvalidAndSameIndex()
        {
            var product = R.List(service, "WagonProductsHere")[0];
            string productId = R.Get<string>(product, "id");
            Assert.IsTrue(R.CallOutString(service, "TryPurchaseWagon", productId, out string failReason), failReason);

            Assert.IsFalse(R.Call<bool>(service, "TryMoveWagon", 0, 0));
            Assert.IsFalse(R.Call<bool>(service, "TryMoveWagon", -1, 0));
            Assert.IsFalse(R.Call<bool>(service, "TryMoveWagon", 0, service.WagonCount));
        }

        [Test]
        public void TrySellWagon_SellsEmptyWagon_RejectsLoadedOrLastWagon()
        {
            var product = R.List(service, "WagonProductsHere")[0];
            string productId = R.Get<string>(product, "id");
            Assert.IsTrue(R.CallOutString(service, "TryPurchaseWagon", productId, out string failReason), failReason);
            Assert.AreEqual(2, service.WagonCount);

            // Wagon 0 has starting cargo -> cannot bulk-sell before entering market
            Assert.Greater(R.Get<int>(service.TrainWagons[0], "OccupiedCells"), 0);
            Assert.IsFalse(R.CallOutString(service, "TrySellWagon", 0, out string loadedFail));
            Assert.AreEqual("saleUnavailable", loadedFail);

            // Entering market enables bulk-selling loaded wagon or selling empty wagon
            Assert.IsTrue(R.Call<bool>(service, "TryEnterMarket"));

            // Wagon 1 is empty -> can sell
            var emptyWagon = service.TrainWagons[1];
            long expectedSale = R.Get<long>(emptyWagon, "WagonSalePrice");
            long fundsBefore = service.Funds;
            Assert.IsTrue(R.Call<bool>(service, "SelectWagon", 0));
            Assert.IsTrue(R.Call<bool>(service, "SelectWagon", 1));

            Assert.IsTrue(R.CallOutString(service, "TrySellWagon", 1, out string sellFail), sellFail);
            Assert.AreEqual(1, service.WagonCount);
            Assert.AreEqual(fundsBefore + expectedSale, service.Funds);
            Assert.AreEqual(0, service.CurrentWagonIndex);
            Assert.IsNotNull(service.Train);

            // Last wagon cannot be sold even if empty
            var placements = R.List(service.TrainWagons[0], "Placements");
            foreach (var p in placements)
            {
                R.Call(service.TrainWagons[0], "Remove", p);
            }
            Assert.AreEqual(0, R.Get<int>(service.TrainWagons[0], "OccupiedCells"));
            Assert.IsFalse(R.CallOutString(service, "TrySellWagon", 0, out string lastFail));
            Assert.AreEqual("saleLastWagon", lastFail);
        }

        [Test]
        public void WagonProductsHere_OrderedByNormal_GeneralSpecial_RegionalSpecial()
        {
            var tables = TableManager.Instance;
            foreach (var city in tables.Cities)
            {
                R.Set(service, "currentCityId", city.id);
                var products = R.List(service, "WagonProductsHere");
                int lastRank = -1;
                foreach (var product in products)
                {
                    bool randomSale = R.Get<bool>(product, "randomSale");
                    string saleRegionId = R.Get<string>(product, "saleRegionId");
                    int rank = !string.IsNullOrEmpty(saleRegionId) ? 2 : (randomSale ? 1 : 0);
                    Assert.GreaterOrEqual(rank, lastRank, $"City {city.id} wagon products out of category order");
                    lastRank = rank;
                }
            }
        }
    }
}
