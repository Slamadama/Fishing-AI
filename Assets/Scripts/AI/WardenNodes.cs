// The leaves of WardenBrain.asset. Each node is a thin call into ShoreWarden, so the behaviour
// graph owns the decision structure and the component owns physics, animation and damage.
using System;
using Unity.Behavior;
using Unity.Properties;
using UnityEngine;

namespace WardenAI
{
    [Serializable, GeneratePropertyBag]
    [Condition(name: "Warden Enraged", id: "8f3c2a71d54b4e6790a1c2d3e4f50617")]
    public partial class WardenEnragedCondition : Condition
    {
        public override bool IsTrue()
        {
            ShoreWarden warden = ShoreWarden.FindOn(GameObject);
            return warden != null && warden.CanHunt;
        }
    }

    [Serializable, GeneratePropertyBag]
    [Condition(name: "Warden Bite Range", id: "4d2e8a91c73f45b0a6d5e4c3b2a19087")]
    public partial class WardenBiteRangeCondition : Condition
    {
        public override bool IsTrue()
        {
            ShoreWarden warden = ShoreWarden.FindOn(GameObject);
            return warden != null && warden.InBiteRange;
        }
    }

    [Serializable, GeneratePropertyBag]
    [NodeDescription(name: "Warden Patrol", id: "a1b2c3d4e5f60718293a4b5c6d7e8f90")]
    public partial class WardenPatrolAction : Unity.Behavior.Action
    {
        protected override Status OnStart() => Tick();
        protected override Status OnUpdate() => Tick();

        private Status Tick()
        {
            ShoreWarden warden = ShoreWarden.FindOn(GameObject);
            return warden != null ? warden.BtPatrol() : Status.Failure;
        }
    }

    [Serializable, GeneratePropertyBag]
    [NodeDescription(name: "Warden Chase", id: "0f1e2d3c4b5a69788796a5b4c3d2e1f0")]
    public partial class WardenChaseAction : Unity.Behavior.Action
    {
        protected override Status OnStart() => Tick();
        protected override Status OnUpdate() => Tick();

        private Status Tick()
        {
            ShoreWarden warden = ShoreWarden.FindOn(GameObject);
            return warden != null ? warden.BtChase() : Status.Failure;
        }
    }

    [Serializable, GeneratePropertyBag]
    [NodeDescription(name: "Warden Bite", id: "9a8b7c6d5e4f30211203f4e5d6c7b8a9")]
    public partial class WardenBiteAction : Unity.Behavior.Action
    {
        protected override Status OnStart() => Tick();
        protected override Status OnUpdate() => Tick();

        private Status Tick()
        {
            ShoreWarden warden = ShoreWarden.FindOn(GameObject);
            return warden != null ? warden.BtBite() : Status.Failure;
        }
    }
}
