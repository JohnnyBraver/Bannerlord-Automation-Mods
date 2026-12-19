import unittest
import walk


class WalkTests(unittest.TestCase):
    def test_routes_share_start_and_partition_map(self):
        towns = [type("Town", (), {"id": i})() for i in range(53)]
        xy = {i: (i, 0) for i in range(53)}
        starts = set()
        for style in ("regional", "balanced", "international", "random"):
            route, pool, length = walk.journey(towns, xy, style, 10, 42)
            self.assertEqual(len(route), 10)
            self.assertEqual(len(set(route + pool)), 53)
            self.assertEqual((route, pool, length), walk.journey(towns, xy, style, 10, 42))
            starts.add(route[0])
            if style == "international":
                self.assertEqual(length, 9)
        self.assertEqual(len(starts), 1)

    def test_split_mark_matches_best_available_bids(self):
        class Town:
            def __init__(self, start):
                self.start = start

            def quote(self, item, delta, sell):
                return max(1, self.start - delta)

        group = tuple(Town(n) for n in (6, 10, 8))
        expected = sorted((t.quote("fish", i, True) for t in group for i in range(20)), reverse=True)
        for count in (0, 7, 2, 20, 12):
            self.assertEqual(walk.split_mark(group, "fish", count), sum(expected[:count]))

    def test_no_portfolio_can_sell_other_portfolios_inventory(self):
        class Town:
            gold = 10000
            name = "Test"
            def __init__(self, price):
                self.price = price
                self.rows = {"grain": {"merchantStock": 100}}

            def neutral(self, item, delta):
                return self.price

            def quote(self, item, delta, sell):
                return self.price

            def mark(self, item, n):
                return self.price*n

        original = walk.BASE.copy()
        self.addCleanup(walk.BASE.update, original)
        self.addCleanup(walk.BASE.clear)
        walk.BASE.clear()
        walk.BASE["grain"] = 10
        party = dict(gold=1000, cargoCapacity=1000, cargoWeight=980)
        initial = dict(grain=8)
        for model in walk.MODELS:
            result, buys, sold = walk.simulate(model, [Town(5), Town(15)], [Town(10)]*3,
                                               party, initial, {"grain": 50}, 5, None)
            self.assertEqual((buys["grain"], sold["grain"], result["cash"]), (2, 2, 20))
            self.assertEqual(initial["grain"], 8)


if __name__ == "__main__":
    unittest.main()
