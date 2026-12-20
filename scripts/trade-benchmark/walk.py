"""Offline saturation experiment for Core settlement dumps. Python 3.10+."""
import argparse
import csv
import heapq
import json
import math
import random
import statistics
import xml.etree.ElementTree as ET
from collections import Counter
from functools import lru_cache
from pathlib import Path

# Single-item categories with complete quotes and inputs across the snapshot.
# Unit values from the SIGNAL log, all 10 weight. Excludes smithing inputs.
VALUES = dict(grain=10, meat=30, grape=20, fish=12, beer=50, date_fruit=50,
            olives=30, butter=25, cheese=40, fur=400, linen=245, leather=230,
            clay=18, pottery=210, planks=180, felt=230, oil=290, flax=15,
            cotton=80, hides=50, wine=90, wool=22, tools=250, jewelry=675, velvet=575, silver=100, salt=40)
BASE = {}
FOOD = set("grain meat grape fish beer date_fruit olives butter cheese".split())
MODELS = ("cargo", "value", "dump", "depth")


class Market:
    def __init__(self, town):
        self.id = town["id"]
        self.name = town["name"]
        self.gold = town["market"]["merchantGold"]
        self.rows = {x["itemId"]: x for x in town["market"]["items"]
                     if not x["modifierId"] and x["itemId"] in BASE}
        assert self.rows.keys() == BASE.keys(), self.name
        self.inputs = {}
        for k, x in self.rows.items():
            m = x["marketInputs"]
            assert x["categoryId"] == k and x["vanillaSell"] > 0 and x["vanillaBuy"] > 0
            self.inputs[k] = (m["demand"], 2 + .1*m["supply"] + .04*m["stockValue"])

    @lru_cache(None)
    def factor(self, k, delta):
        demand, scale = self.inputs[k]
        return max(.1, min(10, (demand / (scale + .04*BASE[k]*delta))**.6))

    @lru_cache(None)
    def quote(self, k, delta, sell):
        # Anchor to observed quotes. Midpoint of the rounding bin estimates
        # the underlying unrounded price as the dump lacks exact modifiers.
        start = self.rows[k]["vanillaSell" if sell else "vanillaBuy"]
        if not delta:
            return start
        ratio = self.factor(k, delta + sell) / self.factor(k, int(sell))
        return max(1, math.floor((start+.5)*ratio) if sell else math.ceil((start-.5)*ratio))

    @lru_cache(None)
    def neutral(self, k, delta):
        return math.ceil(1.06 * BASE[k] * self.factor(k, delta))

    @lru_cache(None)
    def mark(self, k, amount):
        # Unconstrained endpoint valuation, not a transaction.
        return sum(self.quote(k, i, True) for i in range(amount))


@lru_cache(maxsize=5000)
def split_curve(group, k):
    return [0], [(-m.quote(k, 0, True), i, 0) for i, m in enumerate(group)]


def split_mark(group, k, units):
    # Extend the shared prefix of descending marginal bids only as needed.
    values, queue = split_curve(group, k)
    if len(values) == 1:
        heapq.heapify(queue)
    while len(values) <= units:
        price, i, n = queue[0]
        values.append(values[-1] - price)
        heapq.heapreplace(queue, (-group[i].quote(k, n+1, True), i, n+1))
    return values[units]


def extra(model, market, k, surplus, ref, delta, resistance=100):
    if model == "cargo":
        return 0
    if model == "value":
        return ref * min(1, BASE[k]*surplus/50000)
    bid = market.quote(k, delta, True)
    end = market.quote(k, delta + surplus, True)
    if model in ("absolute", "hybrid", "cheap"):
        basis = bid if model == "absolute" else math.sqrt(ref*bid) if model == "hybrid" else min(ref, bid)
        return basis * max(0, 1-end/bid) * (resistance/100)
    if model in ("dump", "discount"):
        return ref * max(0, 1-end/bid) * (resistance/100)
    if surplus < 2:
        return 0
    target = 1.1*ref
    slope = ((bid/end)**(1/.6)-1) * (target/bid)**(1/.6) / surplus
    return target * (1-(1+slope*(surplus//2))**(-.6))


def simulate(model, route, marks, party, initial, totals, count, trace, resistance=100, inventory_cost=10):
    bag = initial.copy()
    basis = Counter()
    realized = 0
    opening_left = initial.copy()
    purchases = Counter()
    resold = Counter()
    cash = party["gold"]
    capacity = party["cargoCapacity"]
    slots = sum(bag.values()) + math.floor((capacity-party["cargoWeight"])/10)
    grape_peak = bag.get("grape", 0)
    sold = bought = full = 0
    world = totals.copy()
    for market in route:
        change = dict.fromkeys(BASE, 0)
        gold = market.gold
        before = cash
        queue = []

        def ratio(k):
            price = market.neutral(k, change[k])
            return price*count/(world[k]-market.neutral(k, 0)+price)

        def offer(k):
            if change[k] > 0 or -change[k] >= market.rows[k]["merchantStock"]:
                return
            r = ratio(k)
            if r >= .80:
                return
            ask = market.quote(k, change[k], False)
            ref = market.quote(k, change[k], True) / max(.01, 1-round(100*(1-r))/100)
            cost = inventory_cost*min(1, bag[k]*10/capacity)
            cost += extra(model, market, k, max(0, bag[k]-reserve(k)),
                          refs[k] if model == "value" else ref, change[k],
                          75 if model == "discount" and round(100*(1-r)) >= 30 else resistance)
            gain = ref - ask - cost
            if gain > 0:
                heapq.heappush(queue, (-gain, k, ask))

        refs = {}
        for k in BASE:
            r = ratio(k)
            refs[k] = market.quote(k, 0, True) / (max(.01,round(r,2)) if r < .8 or r > 1.3 else 1)
            while bag[k] > reserve(k) and ratio(k) > 1.30:
                price = market.quote(k, change[k], True)
                if price > gold:
                    break
                cash += price
                gold -= price
                bag[k] -= 1
                if opening_left[k] > reserve(k):
                    opening_left[k] -= 1
                else:
                    resold[k] += 1
                    realized += price - basis[k]
                change[k] += 1
                sold += 1
            offer(k)
        space = slots - sum(bag.values())
        while space > 0 and queue:
            _, k, price = heapq.heappop(queue)
            if cash < price:
                continue
            cash -= price
            gold += price
            change[k] -= 1
            bag[k] += 1
            basis[k] += (price-basis[k]) / (bag[k]-opening_left[k])
            purchases[k] += 1
            space -= 1
            bought += 1
            offer(k)
        grape_peak = max(grape_peak, bag.get("grape", 0))
        full += space <= 0
        assert cash + gold == before + market.gold and min(cash, gold, *bag.values()) >= 0
        for k, delta in change.items():
            assert market.rows[k]["merchantStock"] + delta >= 0
            world[k] += market.neutral(k, delta) - market.neutral(k, 0)
        if trace is not None:
            trace.append(dict(model=model, town=market.name, cash=cash, free_slots=space,
                              trades={k:-n for k,n in change.items() if n}, inventory=bag.copy()))
    net = cash-party["gold"]
    mark = statistics.mean(sum(t.mark(k, max(0, bag[k]-reserve(k))) -
                               t.mark(k, max(0, initial[k]-reserve(k))) for k in BASE) for t in marks)
    groups = [tuple(marks[i:i+3]) for i in range(0,len(marks)-2,3)]
    split = statistics.mean(sum(split_mark(g,k,max(0,bag[k]-reserve(k))) -
                                split_mark(g,k,max(0,initial[k]-reserve(k))) for k in BASE)
                            for g in groups)
    for k in BASE:
        assert 0 <= resold[k] <= purchases[k]
        assert bag[k] == opening_left[k] + purchases[k] - resold[k]
    return dict(realized_resales=round(realized, 2), ending=sum(bag.values()), grape_start=initial.get("grape", 0),
                grape_end=bag.get("grape", 0), grape_peak=grape_peak,
                grape_buys=purchases["grape"], grape_resold=resold["grape"],
                buys=bought, sales=sold, cash=net, full=full, marked=round(net+mark, 2),
                three=round(net+split,2),
                base_mark=net+sum(BASE[k]*(bag[k]-initial[k]) for k in BASE)), purchases, resold


def reserve(k):
    return 8 if k in FOOD else 0


def journey(towns, xy, style, stops, seed):
    rng = random.Random(seed)
    pool = list(towns)
    route = [pool.pop(rng.randrange(len(pool)))]

    def distance(a, b):
        return math.dist(xy[a.id], xy[b.id])

    while len(route) < stops:
        here = route[-1]
        if style == "random":
            target = rng.choice(pool)
        else:
            ranked = sorted(pool, key=lambda t: distance(here, t))
            if style == "regional":
                # Stay near the starting town. Walk through its nearest markets.
                local = sorted(pool, key=lambda t: distance(route[0], t))[:max(3, stops-len(route))]
                target = rng.choice([t for t in ranked if t in local][:2])
            elif style == "balanced":
                target = rng.choice(ranked[2:12] or ranked)
            else:
                target = rng.choice(ranked[-10:])
            # Insert nearby stops if their detour adds at most 12% to this leg.
            direct = distance(here, target)
            budget = direct * 1.12
            while len(route) < stops:
                candidates = [t for t in pool if t != target
                              and distance(t, target) < distance(here, target)
                              and distance(here, t) + distance(t, target) <= budget]
                if not candidates:
                    break
                town = min(candidates, key=lambda t: distance(here, t))
                budget -= distance(here, town)
                route.append(town)
                pool.remove(town)
                here = town
        if len(route) < stops:
            route.append(target)
            pool.remove(target)
    rng.shuffle(pool)
    assert len(set(route)) == stops and not set(route).intersection(pool)
    return route, pool, sum(distance(a,b) for a,b in zip(route,route[1:]))


def write_csv(path, rows):
    with path.open("w", newline="", encoding="utf-8") as f:
        writer = csv.DictWriter(f, fieldnames=rows[0])
        writer.writeheader()
        writer.writerows(rows)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("snapshot", type=Path)
    parser.add_argument("--map", type=Path, required=True)
    parser.add_argument("--runs", type=int, default=100)
    parser.add_argument("--stops", type=int, default=10)
    parser.add_argument("--seed", type=int, default=42)
    parser.add_argument("--empty-start", nargs=2, type=int, metavar=("CAPACITY", "GOLD"))
    parser.add_argument("--inventory-cost", type=int, default=10, choices=range(51), metavar="0..50")
    parser.add_argument("--out", type=Path, default=Path(".tmp/walk"))
    parser.add_argument("--common", action="store_true", help="16 goods covered across the initial three saves")
    parser.add_argument("--sweep", action="store_true", help="Full Dump resistance 0 to 150 percent in 25-point steps")
    parser.add_argument("--discount-test", action="store_true", help="Test 75 percent resistance at displayed discounts of 30 percent or more, otherwise 100")
    parser.add_argument("--normalization", action="store_true", help="Sweep relative, absolute, geometric and discount-only dump costs")
    parser.add_argument("--style", choices=("regional","balanced","international","random"))
    args = parser.parse_args()
    if args.empty_start and (args.empty_start[0] <= 0 or args.empty_start[1] < 0):
        parser.error("Empty starts require positive capacity and nonnegative gold")
    variants = {f"dump-{n}": ("dump", n) for n in range(0,151,25)} if args.sweep else {m:(m,100) for m in MODELS}
    if args.normalization:
        variants = {f"{m}-{n}": (m,n) for n in range(0,151,25) for m in ("dump","absolute","hybrid","cheap")}
    if args.discount_test:
        variants = {"discount": ("discount", 100)}
    data = json.loads(args.snapshot.read_text(encoding="utf-8-sig"))
    raw = sorted((s for s in data["settlements"] if s["type"] == "town"), key=lambda t:t["id"])
    eligible = set(VALUES)
    for t in raw:
        eligible.intersection_update(x["itemId"] for x in t["market"]["items"] if not x["modifierId"]
                                     and x["marketInputs"] and x["vanillaSell"] and x["vanillaBuy"])
    if args.common:
        eligible.intersection_update(list(VALUES)[:20])
        eligible.difference_update(("planks","felt","linen","flax"))
    BASE.clear()
    BASE.update((k,v) for k,v in VALUES.items() if k in eligible)
    towns = [Market(s) for s in raw]
    xy = {t.get("id"): (float(t.get("posX")), float(t.get("posY")))
          for t in ET.parse(args.map).iter("Settlement") if t.get("posX") and t.get("posY")}
    assert BASE and 0 < args.stops <= len(towns)-3 and args.runs > 0
    assert all(t.id in xy for t in towns)
    initial = {k:towns[0].rows[k]["partyStock"] for k in BASE}
    assert all(t.rows[k]["partyStock"] == initial[k] for t in towns for k in BASE)
    if args.empty_start:
        capacity, gold = args.empty_start
        initial = dict.fromkeys(BASE, 0)
        data["party"].update(cargoWeight=0, cargoCapacity=capacity, gold=gold)
    totals = {k:sum(t.neutral(k,0) for t in towns) for k in BASE}
    results, trace, turnover = [], [], []
    print("Trade", data["party"]["tradeSkill"], "goods", len(BASE), "excluded", sorted(set(VALUES)-eligible))
    for style in ([args.style] if args.style else ("regional","balanced","international","random")):
        for run in range(args.runs):
            route, marks, length = journey(towns, xy, style, args.stops, args.seed+run)
            for model, (kind, resistance) in variants.items():
                steps = [] if run == 0 else None
                result, buys, sold = simulate(kind, route, marks, data["party"], initial, totals, len(towns), steps, resistance, args.inventory_cost)
                if steps is not None:
                    trace.append(dict(style=style, model=model, steps=steps))
                key = dict(style=style, run=run, model=model)
                results.append(dict(**key, distance=round(length,2), route=" / ".join(t.name for t in route),
                                    resold=sum(sold.values()), **result))
                for item, n in buys.items():
                    turnover.append(dict(**key, item=item, purchases=n, resold=sold[item]))
    args.out.mkdir(parents=True, exist_ok=True)
    (args.out/"first-route.json").write_text(json.dumps(trace, indent=2), encoding="utf-8")
    write_csv(args.out/"results.csv", results)
    if turnover:
        write_csv(args.out/"turnover.csv", turnover)
    for style in dict.fromkeys(r["style"] for r in results):
        print(style, [round(statistics.mean(r["three"] for r in results if r["style"]==style and r["model"]==model)) for model in variants])


if __name__ == "__main__":
    main()
