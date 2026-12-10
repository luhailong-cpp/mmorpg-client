#!/usr/bin/env python3
"""Build and verify the 52-map world portal topology, region modules, and pre-baked inner walk distances.

Reads the client's formal QdaoMaps20261102 catalog and every map's source.json + walkmask.txt,
places every exit portal on a verified walkable boundary road cell inside the map's spawn connected
component, places every landing point safely outside all return trigger radii (anti-ping-pong),
pre-bakes true walkmask BFS/A* inner distances between every (landing, exit) pair, verifies
BFS reachability + Tarjan SCC = 1 + symmetry + walkability, and emits:
  Assets/Resources/World/QdaoMaps20261102/world_portals.json
"""

from __future__ import annotations

import base64
import heapq
import json
import math
import os
import sys
from collections import deque
from pathlib import Path
from typing import Dict, List, Optional, Tuple

REPO_ROOT = Path(__file__).resolve().parent.parent
RESOURCES_ROOT = REPO_ROOT / "Assets" / "Resources"
CATALOG_PATH = RESOURCES_ROOT / "World" / "QdaoMaps20261102" / "catalog.json"
OUTPUT_PATH = RESOURCES_ROOT / "World" / "QdaoMaps20261102" / "world_portals.json"

# 7 geographic region modules covering all 52 integrated maps (0 omissions, 0 duplicates).
# Each region stores its 2560x1080 World Map anchor coordinate (top-left origin) matching the
# new 52-map World Map illustration layout.
REGIONS = [
    {
        "id": "central",
        "name": "中州主城",
        "subtitle": "归元枢域 · 四门通衢",
        "mapX": 1280,
        "mapY": 620,
        "badgeColorHex": "#1F6F54",
        "sceneIds": [1, 4, 14, 24, 33, 1000, 40140],
    },
    {
        "id": "east_sea",
        "name": "东海仙岛",
        "subtitle": "滨海港湾 · 仙岛渡口",
        "mapX": 2150,
        "mapY": 365,
        "badgeColorHex": "#1E6F8C",
        "sceneIds": [2, 3, 6, 23, 9000, 11000, 23000, 23007],
    },
    {
        "id": "riverlands",
        "name": "江南水乡",
        "subtitle": "灵渡荷泽 · 飞瀑梯田",
        "mapX": 1350,
        "mapY": 845,
        "badgeColorHex": "#2C7A68",
        "sceneIds": [7, 12, 13, 20000, 34, 1007, 24000],
    },
    {
        "id": "woods",
        "name": "桃柳林野",
        "subtitle": "翠谷花原 · 清溪石桥",
        "mapX": 2120,
        "mapY": 645,
        "badgeColorHex": "#4B7A3B",
        "sceneIds": [25, 35, 2000, 3000, 4000, 6000, 7000, 7001],
    },
    {
        "id": "west_peaks",
        "name": "西岭道观",
        "subtitle": "仙府山岳 · 叠瀑雄关",
        "mapX": 390,
        "mapY": 465,
        "badgeColorHex": "#8A5E2B",
        "sceneIds": [15, 16, 27, 29, 30, 31, 15000, 19002],
    },
    {
        "id": "north_snow",
        "name": "凌霄云坛",
        "subtitle": "北冥雪峰 · 浮空仙坛",
        "mapX": 845,
        "mapY": 250,
        "badgeColorHex": "#3A648E",
        "sceneIds": [18000, 19000, 8000, 10100, 33009, 41081, 50001, 60000],
    },
    {
        "id": "underworld",
        "name": "轩辕地宫",
        "subtitle": "幽冥古窟 · 五龙秘潭",
        "mapX": 520,
        "mapY": 770,
        "badgeColorHex": "#6B456A",
        "sceneIds": [10, 11, 22, 28, 8100, 8200],
    },
]

# Human-friendly display names for maps whose catalog name is a legacy numeric placeholder.
FRIENDLY_NAMES: Dict[int, str] = {
    1: "归元城",
    2: "八景岛",
    3: "月汐湾",
    4: "青岚镇",
    6: "沧澜港",
    7: "灵禾渡",
    10: "轩辕坟一层",
    11: "轩辕坟二层",
    12: "荷风水榭",
    13: "玄潮泽",
    14: "听竹里",
    15: "云隐仙府",
    16: "宫观阶台",
    22: "轩辕坟三层",
    23: "北海沙滩",
    24: "无名小镇",
    25: "桃柳林",
    27: "太玄道观",
    28: "五龙窟",
    29: "凤凰山",
    30: "古庙庭院",
    31: "叠云关",
    33: "赤陶集",
    34: "瀑布镇",
    35: "风月谷花坛",
    1000: "青溪古镇",
    1007: "溪桥梯田",
    2000: "清溪古林",
    3000: "碧溪石渡",
    4000: "翠野石桥",
    6000: "林地双坛",
    7000: "幽谷溪桥",
    7001: "溪洞草甸",
    8000: "云纹太极崖",
    8100: "幽洞石厅",
    8200: "环坑石窟",
    9000: "观海长堤",
    10100: "翠崖深谷",
    11000: "翠林渔村",
    15000: "飞瀑仙潭",
    18000: "山顶雪区",
    19000: "雪崖琼宫",
    19002: "望星古镇",
    20000: "水车庭院",
    23000: "椰湾古村",
    23007: "听涛渔寨",
    24000: "稻陌梯田",
    33009: "九崖浮台",
    40140: "归元旧坊",
    41081: "石像演武台",
    50001: "云海莲台",
    60000: "仙海珠台",
}

# Bidirectional world connections: (sceneA, dirA_to_B, sceneB, dirB_to_A, portalKind)
# portalKind: 1=road/gate, 2=ferry/harbor, 3=cavern/tomb, 4=cloud/immortal
CONNECTIONS: List[Tuple[int, str, int, str, int]] = [
    # Region 1: Central Heartland
    (1, "North", 4, "South", 1),
    (1, "East", 14, "West", 1),
    (1, "South", 1000, "North", 1),
    (1, "West", 40140, "East", 1),
    (1, "Southeast", 33, "Northwest", 1),
    (4, "East", 24, "West", 1),
    (14, "South", 33, "North", 1),
    (1000, "East", 33, "West", 1),
    (1000, "West", 40140, "South", 1),
    # Region 2: East Sea Isles & Harbors
    (24, "East", 6, "West", 1),
    (14, "Northeast", 6, "South", 1),
    (6, "North", 3, "South", 2),
    (3, "North", 2, "South", 2),
    (6, "East", 23007, "West", 2),
    (23007, "North", 23, "South", 2),
    (23, "West", 2, "East", 2),
    (23, "East", 9000, "West", 2),
    (9000, "South", 23000, "North", 2),
    (23000, "West", 11000, "East", 1),
    (11000, "North", 23007, "South", 1),
    # Region 3: Southern Riverlands
    (33, "South", 7, "North", 1),
    (1000, "South", 12, "North", 1),
    (12, "East", 7, "West", 2),
    (7, "South", 13, "North", 2),
    (12, "South", 20000, "North", 1),
    (20000, "East", 13, "West", 1),
    (20000, "South", 34, "North", 1),
    (34, "East", 1007, "West", 1),
    (1007, "East", 24000, "West", 1),
    (24000, "North", 13, "South", 1),
    # Region 4: Verdant Woods & Valleys
    (14, "East", 25, "West", 1),
    (25, "East", 35, "West", 1),
    (35, "North", 11000, "South", 1),
    (25, "South", 2000, "North", 1),
    (2000, "East", 4000, "West", 1),
    (35, "South", 4000, "North", 1),
    (2000, "West", 7, "East", 1),
    (2000, "South", 3000, "North", 1),
    (3000, "East", 6000, "West", 1),
    (4000, "South", 6000, "North", 1),
    (3000, "South", 7000, "North", 1),
    (7000, "East", 7001, "West", 1),
    (6000, "South", 7001, "North", 1),
    (7000, "West", 24000, "East", 1),
    # Region 5: Western Immortal Peaks & Temples
    (40140, "West", 19002, "East", 1),
    (4, "West", 15, "East", 1),
    (19002, "North", 15, "South", 1),
    (15, "West", 27, "East", 1),
    (19002, "West", 16, "East", 1),
    (27, "South", 16, "North", 1),
    (16, "West", 31, "East", 1),
    (27, "West", 29, "East", 1),
    (29, "South", 31, "North", 1),
    (29, "West", 15000, "East", 1),
    (31, "South", 30, "North", 1),
    (15000, "South", 30, "West", 1),
    # Region 6: Northern Snow Peaks & Cloud Altars
    (4, "North", 10100, "South", 1),
    (10100, "East", 3, "West", 1),
    (10100, "North", 18000, "South", 4),
    (18000, "West", 19000, "East", 4),
    (15, "North", 19000, "South", 4),
    (19000, "West", 8000, "East", 4),
    (27, "North", 8000, "South", 4),
    (18000, "North", 50001, "South", 4),
    (8000, "North", 33009, "South", 4),
    (33009, "East", 50001, "West", 4),
    (50001, "East", 41081, "West", 4),
    (41081, "East", 60000, "West", 4),
    (60000, "South", 2, "North", 4),
    # Region 7: Ancient Tombs & Dragon Caverns
    (30, "South", 10, "North", 3),
    (10, "South", 11, "North", 3),
    (11, "South", 22, "North", 3),
    (10, "East", 8100, "West", 3),
    (19002, "South", 8100, "North", 3),
    (8100, "South", 8200, "North", 3),
    (11, "East", 8200, "West", 3),
    (8200, "East", 28, "West", 3),
    (22, "East", 28, "South", 3),
    (28, "East", 34, "West", 3),
]

DIR_VECTORS: Dict[str, Tuple[float, float]] = {
    "North": (0.0, 1.0),
    "South": (0.0, -1.0),
    "East": (1.0, 0.0),
    "West": (-1.0, 0.0),
    "Northeast": (0.70710678, 0.70710678),
    "Northwest": (-0.70710678, 0.70710678),
    "Southeast": (0.70710678, -0.70710678),
    "Southwest": (-0.70710678, -0.70710678),
}

TRIGGER_RADIUS_M = 3.2
APPROACH_PREFETCH_RADIUS_M = 20.0
MIN_EXIT_SPACING_M = 12.0
MIN_LANDING_CLEARANCE_M = TRIGGER_RADIUS_M + 3.8  # 7.0 m from any exit center


class MapWalkGrid:
    """Exact mirror of CurrentMapData.IsWalkable and TianyongNavigationGrid domain labeling."""

    def __init__(self, scene_id: int, key: str, source_data: dict, mask_bytes: bytes):
        self.scene_id = scene_id
        self.key = key
        wr = source_data["worldRect"]
        er = source_data["effectiveWorldRect"]
        self.wr_x = float(wr["x"])
        self.wr_y = float(wr["y"])
        self.wr_w = float(wr["width"])
        self.wr_h = float(wr["height"])
        self.er_x_min = float(er["x"])
        self.er_y_min = float(er["y"])
        self.er_x_max = self.er_x_min + float(er["width"])
        self.er_y_max = self.er_y_min + float(er["height"])
        self.cell_size = float(source_data["cellSize"])
        self.cols = int(source_data["walkmaskColumns"])
        self.rows = int(source_data["walkmaskRows"])
        self.mask = mask_bytes
        sp = source_data["spawnWorld"]
        self.spawn = (float(sp["x"]), float(sp["z"]))
        self.main_cells, self.dist_from_spawn = self._compute_spawn_component()

    def cell_to_world(self, cx: int, cz: int) -> Tuple[float, float]:
        wx = self.wr_x + (cx + 0.5) * self.cell_size
        wz = self.wr_y + (cz + 0.5) * self.cell_size
        return (wx, wz)

    def world_to_cell(self, wx: float, wz: float) -> Tuple[int, int]:
        cx = int(math.floor((wx - self.wr_x) / self.cell_size))
        cz = int(math.floor((wz - self.wr_y) / self.cell_size))
        return (cx, cz)

    def is_world_walkable(self, wx: float, wz: float) -> bool:
        if not (self.er_x_min <= wx < self.er_x_max and self.er_y_min <= wz < self.er_y_max):
            return False
        cx = int(math.floor((wx - self.wr_x) / self.cell_size))
        row = self.rows - 1 - int(math.floor((wz - self.wr_y) / self.cell_size))
        if cx < 0 or cx >= self.cols or row < 0 or row >= self.rows:
            return False
        idx = row * self.cols + cx
        return (self.mask[idx >> 3] & (0x80 >> (idx & 7))) != 0

    def is_cell_walkable(self, cx: int, cz: int) -> bool:
        if cx < 0 or cx >= self.cols or cz < 0 or cz >= self.rows:
            return False
        wx, wz = self.cell_to_world(cx, cz)
        return self.is_world_walkable(wx, wz)

    def _compute_spawn_component(self) -> Tuple[List[Tuple[int, int]], Dict[Tuple[int, int], int]]:
        sc = self.world_to_cell(self.spawn[0], self.spawn[1])
        if not self.is_cell_walkable(sc[0], sc[1]):
            raise RuntimeError(f"Scene {self.scene_id} ({self.key}) spawn cell {sc} not walkable!")
        dist: Dict[Tuple[int, int], int] = {sc: 0}
        q = deque([sc])
        cells: List[Tuple[int, int]] = []
        while q:
            cx, cz = q.popleft()
            cells.append((cx, cz))
            d = dist[(cx, cz)] + 1
            for dx, dz in ((1, 0), (-1, 0), (0, 1), (0, -1)):
                nx, nz = cx + dx, cz + dz
                if (nx, nz) not in dist and self.is_cell_walkable(nx, nz):
                    dist[(nx, nz)] = d
                    q.append((nx, nz))
        return cells, dist

    def has_open_neighborhood(self, cx: int, cz: int, radius_cells: int = 1) -> bool:
        for dx in range(-radius_cells, radius_cells + 1):
            for dz in range(-radius_cells, radius_cells + 1):
                if (cx + dx, cz + dz) not in self.dist_from_spawn:
                    return False
        return True

    def pick_exit_point(
        self, direction: str, existing_exits: List[Tuple[float, float]]
    ) -> Tuple[float, float]:
        vx, vz = DIR_VECTORS[direction]
        sx, sz = self.spawn
        best_cell: Optional[Tuple[int, int]] = None
        best_score = -1e18

        # First pass: prefer walkable cells with 3x3 open clearance & good spacing from existing exits
        for require_open in (True, False):
            for min_spacing in (MIN_EXIT_SPACING_M, 8.5, 5.0):
                for cx, cz in self.main_cells:
                    if require_open and not self.has_open_neighborhood(cx, cz, 1):
                        continue
                    wx, wz = self.cell_to_world(cx, cz)
                    # Keep slight margin from map outer border so portal ring stays visible
                    if (
                        wx < self.er_x_min + 2.0
                        or wx > self.er_x_max - 2.0
                        or wz < self.er_y_min + 2.0
                        or wz > self.er_y_max - 2.0
                    ):
                        continue
                    # Keep away from spawn so player doesn't spawn inside an exit
                    if math.hypot(wx - sx, wz - sz) < MIN_LANDING_CLEARANCE_M + 1.0:
                        continue
                    if any(math.hypot(wx - ex, wz - ez) < min_spacing for ex, ez in existing_exits):
                        continue
                    rx, rz = wx - sx, wz - sz
                    # Directional projection minus mild lateral penalty to favor true edge roads
                    proj = rx * vx + rz * vz
                    perp = abs(rx * (-vz) + rz * vx)
                    score = proj - 0.18 * perp
                    if score > best_score:
                        best_score = score
                        best_cell = (cx, cz)
                if best_cell is not None:
                    return self.cell_to_world(best_cell[0], best_cell[1])

        raise RuntimeError(f"Could not pick exit point for scene {self.scene_id} dir={direction}")

    def pick_safe_landing(
        self, exit_pos: Tuple[float, float], all_exits: List[Tuple[float, float]]
    ) -> Tuple[float, float]:
        """BFS from exit_pos inward toward spawn, picking the closest walkable cell in the main
        connected component that is safely outside EVERY exit's trigger radius + buffer."""
        start = self.world_to_cell(exit_pos[0], exit_pos[1])
        visited = {start}
        q = deque([start])
        candidates: List[Tuple[float, Tuple[float, float]]] = []
        while q:
            cx, cz = q.popleft()
            wx, wz = self.cell_to_world(cx, cz)
            d_exit = math.hypot(wx - exit_pos[0], wz - exit_pos[1])
            if d_exit >= MIN_LANDING_CLEARANCE_M:
                if all(math.hypot(wx - ex, wz - ez) >= MIN_LANDING_CLEARANCE_M for ex, ez in all_exits):
                    if self.has_open_neighborhood(cx, cz, 1):
                        return (round(wx, 2), round(wz, 2))
                    candidates.append((d_exit, (round(wx, 2), round(wz, 2))))
                    if len(candidates) >= 8:
                        break
            for dx, dz in ((1, 0), (-1, 0), (0, 1), (0, -1)):
                nx, nz = cx + dx, cz + dz
                if (nx, nz) not in visited and (nx, nz) in self.dist_from_spawn:
                    visited.add((nx, nz))
                    q.append((nx, nz))
        if candidates:
            candidates.sort(key=lambda t: t[0])
            return candidates[0][1]
        # Ultimate fallback: spawn if it's clear of all exits
        if all(math.hypot(self.spawn[0] - ex, self.spawn[1] - ez) >= MIN_LANDING_CLEARANCE_M for ex, ez in all_exits):
            return (round(self.spawn[0], 2), round(self.spawn[1], 2))
        raise RuntimeError(f"Could not find safe landing for scene {self.scene_id} near {exit_pos}")

    def shortest_walk_distance(self, a: Tuple[float, float], b: Tuple[float, float]) -> float:
        """Exact 8-neighbor Dijkstra walk distance on walkmask (in world meters)."""
        sa = self.world_to_cell(a[0], a[1])
        sb = self.world_to_cell(b[0], b[1])
        if sa == sb:
            return 0.0
        pq: List[Tuple[float, int, int]] = [(0.0, sa[0], sa[1])]
        best: Dict[Tuple[int, int], float] = {sa: 0.0}
        step_ortho = self.cell_size
        step_diag = self.cell_size * 1.41421356
        neighbors = (
            (1, 0, step_ortho),
            (-1, 0, step_ortho),
            (0, 1, step_ortho),
            (0, -1, step_ortho),
            (1, 1, step_diag),
            (1, -1, step_diag),
            (-1, 1, step_diag),
            (-1, -1, step_diag),
        )
        while pq:
            d, cx, cz = heapq.heappop(pq)
            if (cx, cz) == sb:
                return round(d, 2)
            if d > best.get((cx, cz), 1e18) + 1e-6:
                continue
            for dx, dz, cost in neighbors:
                nx, nz = cx + dx, cz + dz
                if (nx, nz) not in self.dist_from_spawn:
                    continue
                if dx != 0 and dz != 0:
                    if (cx + dx, cz) not in self.dist_from_spawn or (cx, cz + dz) not in self.dist_from_spawn:
                        continue
                nd = d + cost
                if nd < best.get((nx, nz), 1e18):
                    best[(nx, nz)] = nd
                    heapq.heappush(pq, (nd, nx, nz))
        return round(math.hypot(a[0] - b[0], a[1] - b[1]), 2)


def tarjan_scc(nodes: List[int], adj: Dict[int, List[int]]) -> List[List[int]]:
    index_counter = [0]
    indices: Dict[int, int] = {}
    lowlink: Dict[int, int] = {}
    stack: List[int] = []
    on_stack: set[int] = set()
    sccs: List[List[int]] = []

    def strongconnect(v: int) -> None:
        indices[v] = lowlink[v] = index_counter[0]
        index_counter[0] += 1
        stack.append(v)
        on_stack.add(v)
        for w in adj.get(v, []):
            if w not in indices:
                strongconnect(w)
                lowlink[v] = min(lowlink[v], lowlink[w])
            elif w in on_stack:
                lowlink[v] = min(lowlink[v], indices[w])
        if lowlink[v] == indices[v]:
            comp: List[int] = []
            while True:
                w = stack.pop()
                on_stack.remove(w)
                comp.append(w)
                if w == v:
                    break
            sccs.append(comp)

    sys.setrecursionlimit(max(1000, len(nodes) * 4))
    for n in nodes:
        if n not in indices:
            strongconnect(n)
    return sccs


def main() -> None:
    catalog = json.loads(CATALOG_PATH.read_text(encoding="utf-8"))
    catalog_maps = catalog["maps"]
    catalog_ids = [int(m["sceneId"]) for m in catalog_maps]
    catalog_by_id = {int(m["sceneId"]): m for m in catalog_maps}

    # Verify regions partition all catalog maps cleanly
    region_ids: List[int] = []
    scene_to_region: Dict[int, str] = {}
    for reg in REGIONS:
        for sid in reg["sceneIds"]:
            if sid in scene_to_region:
                raise RuntimeError(f"Duplicate sceneId {sid} across regions!")
            scene_to_region[sid] = reg["id"]
            region_ids.append(sid)
    if set(region_ids) != set(catalog_ids):
        missing = set(catalog_ids) - set(region_ids)
        extra = set(region_ids) - set(catalog_ids)
        raise RuntimeError(f"Region coverage mismatch! missing={missing}, extra={extra}")

    # Load every map's walkmask
    grids: Dict[int, MapWalkGrid] = {}
    for m in catalog_maps:
        sid = int(m["sceneId"])
        app = next((a for a in m["appearances"] if a["id"] == m["defaultAppearance"]), m["appearances"][0])
        folder = RESOURCES_ROOT / Path(app["resourceRoot"])
        source = json.loads((folder / "source.json").read_text(encoding="utf-8"))
        mask_b64 = (folder / "walkmask.txt").read_text(encoding="utf-8").strip()
        grids[sid] = MapWalkGrid(sid, m["key"], source, base64.b64decode(mask_b64))

    # Assign exit positions per map
    exits_by_scene: Dict[int, List[Tuple[float, float]]] = {sid: [] for sid in catalog_ids}
    edge_specs: List[dict] = []
    next_portal_id = 1001

    for a, dir_ab, b, dir_ba, kind in CONNECTIONS:
        if a not in grids or b not in grids:
            raise RuntimeError(f"Connection references unknown scene: {a} <-> {b}")
        pid_ab = next_portal_id
        pid_ba = next_portal_id + 1
        next_portal_id += 2

        pos_a = grids[a].pick_exit_point(dir_ab, exits_by_scene[a])
        exits_by_scene[a].append(pos_a)
        pos_b = grids[b].pick_exit_point(dir_ba, exits_by_scene[b])
        exits_by_scene[b].append(pos_b)

        edge_specs.append({
            "portalId": pid_ab,
            "pairPortalId": pid_ba,
            "fromSceneId": a,
            "toSceneId": b,
            "exitDirection": dir_ab,
            "entryDirection": dir_ba,
            "portalKind": kind,
            "fromPos": pos_a,
            "pairExitPosOnTarget": pos_b,
        })
        edge_specs.append({
            "portalId": pid_ba,
            "pairPortalId": pid_ab,
            "fromSceneId": b,
            "toSceneId": a,
            "exitDirection": dir_ba,
            "entryDirection": dir_ab,
            "portalKind": kind,
            "fromPos": pos_b,
            "pairExitPosOnTarget": pos_a,
        })

    # Assign safe landing positions on target scene (clear of ALL target exits)
    portals_json: List[dict] = []
    for spec in edge_specs:
        to_sid = spec["toSceneId"]
        landing = grids[to_sid].pick_safe_landing(spec["pairExitPosOnTarget"], exits_by_scene[to_sid])
        fx, fz = round(spec["fromPos"][0], 2), round(spec["fromPos"][1], 2)
        tx, tz = landing
        portals_json.append({
            "portalId": spec["portalId"],
            "pairPortalId": spec["pairPortalId"],
            "fromSceneId": spec["fromSceneId"],
            "toSceneId": to_sid,
            "fromUnityX": fx,
            "fromUnityZ": fz,
            "toLandingUnityX": tx,
            "toLandingUnityZ": tz,
            # Server Z-up coordinates per WorldCoordinateConverter.UnityToServer: (serverX=unityZ, serverY=unityX, serverZ=0)
            "fromServerX": fz,
            "fromServerY": fx,
            "fromServerZ": 0.0,
            "toLandingServerX": tz,
            "toLandingServerY": tx,
            "toLandingServerZ": 0.0,
            "triggerRadiusMeters": TRIGGER_RADIUS_M,
            "approachPrefetchRadiusMeters": APPROACH_PREFETCH_RADIUS_M,
            "exitDirection": spec["exitDirection"],
            "entryDirection": spec["entryDirection"],
            "portalKind": spec["portalKind"],
            "displayName": f"通往{FRIENDLY_NAMES.get(to_sid, catalog_by_id[to_sid]['name'])}",
            "enabled": True,
        })

    # Pre-bake real walkmask inner distances between every (incoming landing -> outgoing exit) on same map
    portals_by_from: Dict[int, List[dict]] = {sid: [] for sid in catalog_ids}
    portals_by_to: Dict[int, List[dict]] = {sid: [] for sid in catalog_ids}
    for p in portals_json:
        portals_by_from[p["fromSceneId"]].append(p)
        portals_by_to[p["toSceneId"]].append(p)

    inner_distances: List[dict] = []
    for sid in catalog_ids:
        grid = grids[sid]
        # Spawn -> each outgoing exit (used when starting from default spawn or estimating)
        for out_p in portals_by_from[sid]:
            d = grid.shortest_walk_distance(grid.spawn, (out_p["fromUnityX"], out_p["fromUnityZ"]))
            inner_distances.append({
                "sceneId": sid,
                "fromPortalId": 0,
                "toPortalId": out_p["portalId"],
                "walkDistanceMeters": d,
            })
        # Incoming portal landing -> each outgoing exit
        for in_p in portals_by_to[sid]:
            in_pos = (in_p["toLandingUnityX"], in_p["toLandingUnityZ"])
            for out_p in portals_by_from[sid]:
                out_pos = (out_p["fromUnityX"], out_p["fromUnityZ"])
                d = grid.shortest_walk_distance(in_pos, out_pos)
                inner_distances.append({
                    "sceneId": sid,
                    "fromPortalId": in_p["portalId"],
                    "toPortalId": out_p["portalId"],
                    "walkDistanceMeters": d,
                })

    # Verify BFS reachability from 归元城 (1) and compute hops
    adj: Dict[int, List[int]] = {sid: [] for sid in catalog_ids}
    for p in portals_json:
        adj[p["fromSceneId"]].append(p["toSceneId"])

    hops: Dict[int, int] = {1: 0}
    q = deque([1])
    while q:
        u = q.popleft()
        for v in adj[u]:
            if v not in hops:
                hops[v] = hops[u] + 1
                q.append(v)

    if len(hops) != len(catalog_ids):
        raise RuntimeError(f"BFS unreachable scenes: {set(catalog_ids) - set(hops.keys())}")

    sccs = tarjan_scc(catalog_ids, adj)
    if len(sccs) != 1 or len(sccs[0]) != len(catalog_ids):
        raise RuntimeError(f"Graph is not strongly connected! SCC count={len(sccs)}, sizes={[len(c) for c in sccs]}")

    # Double-check walkability and anti-ping-pong clearance for every portal
    for p in portals_json:
        fg = grids[p["fromSceneId"]]
        tg = grids[p["toSceneId"]]
        if not fg.is_world_walkable(p["fromUnityX"], p["fromUnityZ"]):
            raise RuntimeError(f"Exit not walkable: portal {p['portalId']}")
        if not tg.is_world_walkable(p["toLandingUnityX"], p["toLandingUnityZ"]):
            raise RuntimeError(f"Landing not walkable: portal {p['portalId']}")
        for other in portals_by_from[p["toSceneId"]]:
            dist = math.hypot(
                p["toLandingUnityX"] - other["fromUnityX"],
                p["toLandingUnityZ"] - other["fromUnityZ"],
            )
            if dist < TRIGGER_RADIUS_M + 2.0:
                raise RuntimeError(
                    f"Ping-pong violation on portal {p['portalId']} landing near exit {other['portalId']} (dist={dist:.2f}m)"
                )

    # Build scene metadata with BFS hop tier & region membership
    scenes_meta = []
    for sid in sorted(catalog_ids):
        m = catalog_by_id[sid]
        scenes_meta.append({
            "sceneId": sid,
            "key": m["key"],
            "displayName": FRIENDLY_NAMES.get(sid, m["name"]),
            "regionId": scene_to_region[sid],
            "hopsFromMainCity": hops[sid],
            "neighborSceneIds": sorted(set(adj[sid])),
        })

    output = {
        "schemaVersion": 1,
        "mainCitySceneId": 1,
        "sceneCount": len(catalog_ids),
        "portalCount": len(portals_json),
        "sccCount": len(sccs),
        "maxHopsFromMainCity": max(hops.values()),
        "regions": REGIONS,
        "scenes": scenes_meta,
        "portals": portals_json,
        "innerWalkDistances": inner_distances,
    }

    OUTPUT_PATH.write_text(json.dumps(output, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
    print(
        f"OK: wrote {OUTPUT_PATH.relative_to(REPO_ROOT)} | "
        f"scenes={len(catalog_ids)} portals={len(portals_json)} "
        f"innerDistances={len(inner_distances)} SCC={len(sccs)} maxHops={max(hops.values())}"
    )
    for h in range(max(hops.values()) + 1):
        names = [FRIENDLY_NAMES[s] for s, d in sorted(hops.items()) if d == h]
        print(f"  Hop {h} ({len(names):2d}): {', '.join(names)}")


if __name__ == "__main__":
    main()
