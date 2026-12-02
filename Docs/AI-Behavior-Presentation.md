# Two Brains, One Pattern
### How Unity Behavior graphs drive the fish and the Shore Warden

*A short presentation built from the actual graph assets and C# leaf nodes in this project.*

---

## 1. The 30-second version

- **The graph owns the decision.** What to do next, in what order, and when to interrupt.
- **C# owns the body.** Senses (`Condition.IsTrue`) and verbs (`Action.OnUpdate`) that touch the world.
- **The blackboard owns the memory.** Shared variables (`Threat`, `ChaseDistance`, `IsPredator`, …) bind graph fields to runtime data.
- **One contract connects them:** the graph ticks a node; the node returns `Running`, `Success`, or `Failure`.

> Speaker notes: Everything else in this deck is a detail of those four sentences.

---

## 2. The same pattern, twice

| | Fish | Shore Warden |
|---|---|---|
| Graph asset | `Assets/Scripts/Fish/Brain/FishBrain.asset` | `Assets/Scripts/AI/WardenBrain.asset` |
| Leaf code | `FishRoamAction`, `FishFleeAction`, `FishChargeAction`, `ThreatWithinDistanceCondition` | `WardenPatrolAction`, `WardenChaseAction`, `WardenBiteAction`, `WardenEnragedCondition`, `WardenBiteRangeCondition` |
| Body / movement | `FishMotor` | `NavMeshAgent` created by `ShoreWarden` |
| Personality data | blackboard overrides on Prey / Predator templates | journal state + `ShoreWarden.CanHunt` |
| Hostile trigger | `IsPredator` + distance | journal 9/9 complete |

> Speaker notes: The fish is the simple example; the warden is the same architecture with a different body and a story gate.

---

## 3. From asset to running brain

```text
FishBrain.asset / WardenBrain.asset
        │  Unity imports and compiles the authoring graph
        ▼
BehaviorGraph (runtime sub-asset inside the same .asset)
        │  assigned to
        ▼
BehaviorGraphAgent on the GameObject
        │  ticks every frame
        ▼
Condition.IsTrue()  ──►  true / false
Action.OnStart() → Action.OnUpdate()  ──►  Running / Success / Failure
```

- The `.asset` is **data**, not code.
- The C# classes are the **only** place that reads input or moves a transform.
- The graph editor is the only place that decides **order and priority**.

> Speaker notes: Point at the `m_RuntimeGraph` field in the asset. The editor graph and the runtime graph live in the same file, which is why the scene can reference one fileID.

---

## 4. The fish tree

```text
Start
└─ Selector  ("Try In Order")
   ├─ Guard: Threat within FleeDistance          [observer: LowerPriority]
   │  └─ Flee From Threat
   ├─ Guard: Threat within ChaseDistance
   │        AND IsPredator == true               [observer: LowerPriority]
   │  └─ Charge At Threat
   └─ Swim Around
```

Read it as three questions, asked left to right:

1. **Is the player too close for comfort?** → flee.
2. **Am I a predator, and is the player in hunting range?** → charge.
3. **Otherwise** → wander around home.

> Speaker notes: The first matching branch wins. Because the guards observe lower-priority siblings, a threat can interrupt the roam mid-swim.

---

## 5. The fish blackboard (shared memory)

| Variable | Type | Default | Set by | Read by |
|---|---|---|---|---|
| `Self` | `GameObject` | the agent | `BehaviorGraphAgent` | every node (implicit) |
| `Threat` | `GameObject` | — | Prey/Predator template override (the player) | both guards, Flee, Charge |
| `ChaseDistance` | `float` | `20` | Predator override `18`, Prey override `0.1` | chase guard |
| `FleeDistance` | `float` | `3` | Prey override `18`, Predator override `0.1` | flee guard |
| `IsPredator` | `bool` | `false` | Predator override `true` | chase guard |

The graph does **not** know species names. It only reads these five values.

> Speaker notes: This is the key slide for "data-driven AI". Same graph, same scripts, different numbers = different animal.

---

## 6. The fish leaves (graph node → C# class)

| Graph node | C# class | Kind | Reads | Does |
|---|---|---|---|---|
| Threat Within Distance | `ThreatWithinDistanceCondition` | Condition | `Threat`, `Distance` | 3D distance check; missing threat = `false` |
| Swim Around | `FishRoamAction` | Action | `RoamRadius`, `VerticalRange`, `SwimSpeed`, `PauseSeconds`, `ArriveTolerance` | picks a random point in the home bubble, swims, pauses, hands control back every 2 s |
| Flee From Threat | `FishFleeAction` | Action | `Threat`, `Duration`, `SwimSpeed`, `LeashRadius`, `VerticalRange` | timed burst directly away from the threat, clamped to the bubble |
| Charge At Threat | `FishChargeAction` | Action | `Threat`, `Duration`, `SwimSpeed`, `StopDistance`, `LeashRadius`, `VerticalRange` | timed burst toward the threat, stops short of the player |

Shared helper: `FishSwimArea.Clamp` / `RandomPoint` keeps every destination inside the fish's home bubble.

> Speaker notes: Each action is deliberately small. The graph handles "when"; the action handles "how far / how fast / for how long".

---

## 7. What the binding looks like in code

```csharp
[Serializable, GeneratePropertyBag]
[NodeDescription(
    name: "Swim Around",
    story: "Swim around near [RoamRadius] m of home",
    category: "Fish",
    id: "3c9a1e7b5d2f4a8c9b0e6d1f3a7c5b28")]
public partial class FishRoamAction : Unity.Behavior.Action
{
    [SerializeReference] public BlackboardVariable<float> RoamRadius
        = new BlackboardVariable<float>(5f);

    protected override void OnSetup() { m_Motor = GameObject.GetComponent<FishMotor>(); }
    protected override Status OnStart() { /* pick or resume a target */ return Status.Running; }
    protected override Status OnUpdate() { /* move, pause, or finish a leg */ }
}
```

- `[NodeDescription(id: ...)]` is the node's **type identity** in the graph asset.
- Each `[SerializeReference] BlackboardVariable<T>` field is a **port** the editor can bind to a blackboard variable.
- `OnSetup` runs once per graph instance; `OnStart` runs every time the node is entered.

> Speaker notes: The `id` is not a GameObject GUID. It is hashed into the graph's `NodeTypeID`, so the class can be renamed or moved without breaking the asset.

---

## 8. Walkthrough: a prey fish sees the player

```text
Player 25 m away
  Selector → flee guard? 25 > 18  → no
           → chase guard? IsPredator = false → no
           → Swim Around                         (roam)

Player 15 m away
  Selector → flee guard? 15 ≤ 18  → YES
           → Flee From Threat                    (1.5 s burst)

Player still 14 m away after the burst
  Selector → flee guard? still true → flee again

Player 20 m away
  Selector → flee guard? false
           → chase guard? IsPredator = false → no
           → Swim Around                         (back to roam)
```

The flee action is a **fixed burst**, not "run until safe". That keeps one flee distance in the graph and avoids the action disagreeing with the guard.

> Speaker notes: The guard is the decision; the action is the muscle. Repeating the burst is the selector doing its job.

---

## 9. Walkthrough: a predator fish

```text
Player 25 m away   → Swim Around
Player 17 m away   → chase guard: 17 ≤ 18 AND IsPredator → Charge At Threat
Charge ends (5 s, or 1.2 m from the player)
  → Selector re-checks → still in range? → charge again
  → player leaves 18 m → Swim Around
```

- `FleeDistance = 0.1` on the predator means the first guard is effectively never true.
- `LeashRadius = 6` / `VerticalRange = 2.5` keep the charge inside the fish's home water.
- `StopDistance = 1.2` ends the charge before the fish vibrates inside the player model.

> Speaker notes: The predator is not a different script. It is the same tree with different blackboard numbers.

---

## 10. Personality is data, not `if (species == ...)`

| Template override | Prey Template | Predator Template |
|---|---|---|
| `Threat` | Player | Player |
| `ChaseDistance` | `0.1` | `18` |
| `FleeDistance` | `18` | `0.1` |
| `IsPredator` | *(default `false`)* | `true` |
| `FishMotor.maxSpeed` | `1` | *(template value)* |

`FishSpawner` only chooses **which template** to clone (`aggressive ? predator : prey`) and dresses the sprite/size/count. It never writes AI logic.

> Speaker notes: This is the cleanest answer to "how do you add a new fish personality?" — add a template or override, not a branch.

---

## 11. The warden tree

```text
Start
└─ Selector
   ├─ Guard: Warden Enraged                      [observer: LowerPriority]
   │  └─ Selector
   │     ├─ Guard: Warden Bite Range             [observer: LowerPriority]
   │     │  └─ Warden Bite
   │     └─ Warden Chase
   └─ Warden Patrol
```

Two nested decisions:

1. **Outer guard:** "Am I allowed to hunt at all?" If not → patrol forever.
2. **Inner guard:** "Am I close enough to bite?" If yes → bite; if not → chase.

Both guards use `ObserverType = LowerPriority`, so they are re-checked while the lower-priority branch is running and can interrupt it immediately.

> Speaker notes: This is why the warden can be mid-patrol and notice the completed journal on the next tick, without patrol code polling the journal.

---

## 12. The warden leaves (graph node → C#)

| Graph node | C# class | Calls | Returns |
|---|---|---|---|
| Warden Enraged | `WardenEnragedCondition` | `ShoreWarden.CanHunt` | `bool` |
| Warden Bite Range | `WardenBiteRangeCondition` | `ShoreWarden.InBiteRange` | `bool` |
| Warden Patrol | `WardenPatrolAction` | `ShoreWarden.BtPatrol()` | `Node.Status` |
| Warden Chase | `WardenChaseAction` | `ShoreWarden.BtChase()` | `Node.Status` |
| Warden Bite | `WardenBiteAction` | `ShoreWarden.BtBite()` | `Node.Status` |

The node classes are intentionally thin:

```csharp
[Condition(name: "Warden Enraged", category: "Warden",
    id: "8f3c2a71d54b4e6790a1c2d3e4f50617")]
public partial class WardenEnragedCondition : Condition
{
    public override bool IsTrue()
    {
        ShoreWarden warden = ShoreWarden.FindOn(GameObject);
        return warden != null && warden.CanHunt;
    }
}
```

> Speaker notes: All the expensive/stateful logic stays in `ShoreWarden`; the graph nodes are adapters.

---

## 13. The one gate that starts the fight

```csharp
public bool CanHunt
{
    get
    {
        if (IsDead || m_Agent == null || !m_Agent.isOnNavMesh) return false;
        if (FishJournal.Instance == null || !FishJournal.Instance.AllCollected) return false;
        if (FishJournal.IsOpen) return false;
        if (DialogueManager.Instance != null && DialogueManager.Instance.IsTalking) return false;
        if (PlayerHealth.Instance == null || PlayerHealth.Instance.IsDead) return false;
        return m_Player != null;
    }
}
```

`FishJournal.AllCollected` is true when every distinct species entry has been caught (9/9). The condition is re-evaluated by the graph, so the warden turns hostile on the next tick after the last catch — once the journal is closed.

> Speaker notes: This is also the "don't attack while the player is reading or talking" rule. It lives in one property, not scattered across nodes.

---

## 14. Walkthrough: from calm patrol to bite

```text
1. Journal incomplete
   CanHunt = false → outer guard fails → Warden Patrol
   (body collider and SpearTarget are disabled: he cannot be hit while calm)

2. 9/9 fish caught, journal closed
   CanHunt = true → outer guard's observer aborts Patrol
   → Wake(): enable collider + SpearTarget, tint red, banner "THE WARDEN STIRS"

3. Player far away
   Bite Range = false → inner selector → Warden Chase
   BtChase clamps the goal to the shore box and samples the NavMesh
   → he runs along the beach, never into the lake

4. Player within 2.6 m
   Bite Range = true → guard aborts Chase → Warden Bite
   BtBite stops the agent, faces the player, deals 18 damage every 1.6 s

5. Player backs off
   Bite Range = false → back to Chase

6. Player lands 8 spear hits (1 damage each vs 8 hp)
   SpearTarget.Killed → OnSpearKilled: disable agent/collider, grey sprite
   IsDead = true → CanHunt = false → the tree falls back to Patrol logic that fails safely
```

> Speaker notes: The bite cooldown is inside `BtBite`, not in the graph, because it is a physical timing detail. The graph only decides *whether* to bite.

---

## 15. The technical contract (the part that makes it work)

| Mechanism | Where it lives | Why it matters |
|---|---|---|
| **Type identity** | `[NodeDescription(id: "...")]` / `[Condition(id: "...")]` | Hashed into `NodeTypeID` (`m_Value0`/`m_Value1`); the graph survives class renames and moves |
| **Field binding** | `[SerializeReference] BlackboardVariable<T>` ↔ `m_FieldValues` / `LinkedVariable` | The same blackboard value can feed several nodes |
| **Tick contract** | `OnStart` / `OnUpdate` → `Status` | `Running` keeps the node; `Success`/`Failure` hands control back to the parent |
| **Priority** | Selector child order | Leftmost true branch wins |
| **Interruption** | `ObserverType: LowerPriority` on guards | A guard can abort a running lower-priority sibling |
| **Lifecycle** | `OnSetup` vs `OnStart` | Cache components once; re-pick targets on every entry |

Example of the identity hash for the warden's enraged guard:

```text
"8f3c2a71d54b4e6790a1c2d3e4f50617"
        │  Unity.Behavior hashes the 128-bit GUID
        ▼
ConditionTypeID:
  m_Value0: 7443970614188719247
  m_Value1: 1659283875886702992
```

> Speaker notes: If the ID changes, the graph shows a missing/placeholder node. That is the one thing you must not edit casually.

---

## 16. Safety rails written into the leaves

| System | Rail | Where |
|---|---|---|
| Fish | Every destination is clamped to the home bubble | `FishSwimArea.Clamp` |
| Fish | Roam hands control back every 2 s so threats are noticed | `FishRoamAction.MaxLegSeconds` |
| Fish | Charge stops 1.2 m short of the player | `FishChargeAction.StopDistance` |
| Fish | Missing threat never counts as "close" | `ThreatWithinDistanceCondition` |
| Warden | Chase goal is clamped to the shore box | `ShoreWarden.ClampToShore` |
| Warden | Any drift below water / outside the box warps him home | `ShoreWarden.ReturnToShore` |
| Warden | Bite uses flat distance, not eye height | `ShoreWarden.InBiteRange` |
| Warden | No hunting while journal/dialogue/death owns the screen | `ShoreWarden.CanHunt` |

The rule of thumb: **the graph decides *what*; the leaf code enforces *where* and *how much*.**

> Speaker notes: This division is what keeps the graphs readable and the physics predictable.

---

## 17. Demo script (if you present live)

**Before the demo:** bake the shore NavMesh. `ShoreWarden.CreateAgent` only accepts NavMesh at or above water level; if the bake is missing it logs `[ShoreWarden] No dry NavMesh under ...` and disables itself. Use `Assets/Editor/WardenSetup.cs` (batch mode) or bake the `NavMesh Surface` over x 395–525, z 610–705.

1. Open `FishBrain.asset` in the Unity Behavior editor. Point at the selector and the two guards.
2. Select the **Prey Template** and **Predator Template** in the scene. Show the blackboard override lists side by side.
3. Play: swim near a prey fish → it flees; approach a predator → it charges.
4. Complete the journal (or set `AllCollected` in the inspector for the demo) → the warden wakes.
5. Let him chase; step into 2.6 m → bite; back off → chase resumes.
6. Spear him 8 times → he dies and the tree goes quiet.

> Speaker notes: If the warden does not move, the shore NavMesh bake is the first thing to check (`ShoreWarden` logs a warning when it cannot find dry NavMesh).

---

## 18. Closing slide

> **The tree is the policy. The C# leaves are the body. The blackboard is the memory.**

- Add behaviour by adding a node and a small class — not by growing a monolith.
- Change personality by changing blackboard data — not by adding species branches.
- Keep physical limits in the leaf code, where they can be tested and reused.

*Questions?*
