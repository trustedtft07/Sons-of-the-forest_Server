using System;
using System.Collections.Generic;
using Bolt;
using Construction;
using Sons.Crafting.Structures;
using SonsSdk;
using SonsSdk.Attributes;
using TheForest;

namespace FinishWalls;

public class FinishWallsMod : SonsMod
{
    // Bolt clamps StructureCraftingNodeAddIngredient.Amount to 0..15.
    private const int MaxAmountPerEvent = 15;
    private const int BatchesPerFrame = 6;

    private readonly struct PendingBatch
    {
        public readonly StructureCraftingNode Node;
        public readonly int ItemId;
        public readonly int Amount;

        public PendingBatch(StructureCraftingNode node, int itemId, int amount)
        {
            Node = node;
            ItemId = itemId;
            Amount = amount;
        }
    }

    private static readonly Queue<PendingBatch> Pending = new();
    private static FinishWallsMod _instance;
    private static int _sentInRun;

    protected override void OnInitializeMod()
    {
        _instance = this;
        OnUpdateCallback = ProcessQueue;
        LoggerInstance.Msg("FinishWalls initialized. Use 'finishwalls' (or 'finishwalls all') in F1 console.");
    }

    protected override void OnSonsSceneInitialized(ESonsScene sonsScene)
    {
        Pending.Clear();
        _sentInRun = 0;
    }

    [DebugCommand("finishwalls")]
    private static void FinishWallsCommand(string args)
    {
        bool includeAll = !string.IsNullOrWhiteSpace(args) &&
                          args.Trim().Equals("all", StringComparison.OrdinalIgnoreCase);

        var nodes = GetActiveNodes();
        if (nodes == null || nodes.Count == 0)
        {
            Report("FinishWalls: no active blueprints found.");
            return;
        }

        Pending.Clear();
        _sentInRun = 0;

        int nodeCount = 0;
        int ingredientCount = 0;
        int skippedDetached = 0;
        bool isClient = BoltNetwork.isRunning && BoltNetwork.isClient;

        for (int i = 0; i < nodes.Count; i++)
        {
            var node = nodes[i];
            if (node == null || node.gameObject == null) continue;
            if (!includeAll && node.GetComponent<ProceduralStructure>() == null) continue;

            var links = node._craftingIngredientLinks;
            if (links == null || links.Count == 0) continue;

            if (isClient)
            {
                var entity = node.GetComponent<BoltEntity>();
                if (entity == null || !entity.isAttached)
                {
                    skippedDetached++;
                    continue;
                }
            }

            bool addedAny = false;
            for (int j = 0; j < links.Count; j++)
            {
                var link = links[j];
                if (link == null || link.Ingredient == null) continue;

                int remaining = link.RemainingCount;
                int itemId = link.Ingredient.ItemId;
                if (remaining <= 0 || itemId <= 0) continue;

                addedAny = true;
                ingredientCount += remaining;

                while (remaining > 0)
                {
                    int chunk = remaining > MaxAmountPerEvent ? MaxAmountPerEvent : remaining;
                    Pending.Enqueue(new PendingBatch(node, itemId, chunk));
                    remaining -= chunk;
                }
            }

            if (addedAny)
                nodeCount++;
        }

        string scope = includeAll ? "blueprint(s)" : "wall blueprint(s)";
        if (nodeCount == 0)
        {
            string note = skippedDetached > 0 ? $" ({skippedDetached} skipped: not synced yet)." : ".";
            Report($"FinishWalls: no incomplete {scope} queued{note}");
            return;
        }

        string detachedNote = skippedDetached > 0 ? $" ({skippedDetached} skipped: not synced yet)." : ".";
        Report($"FinishWalls: queued {nodeCount} {scope}, {ingredientCount} item(s){detachedNote}");
    }

    private static Il2CppSystem.Collections.Generic.List<StructureCraftingNode> GetActiveNodes()
    {
        var system = StructureCraftingSystem._instance;
        if (system != null && system._activeStructureNodes != null && system._activeStructureNodes.Count > 0)
            return system._activeStructureNodes;

        return StructureCraftingNode.StructureNodes;
    }

    private static void ProcessQueue()
    {
        if (Pending.Count == 0) return;

        bool isRunning = BoltNetwork.isRunning;
        bool isClient = isRunning && BoltNetwork.isClient;

        int processed = 0;
        while (processed < BatchesPerFrame && Pending.Count > 0)
        {
            var batch = Pending.Dequeue();
            processed++;

            if (batch.Node == null || batch.Node.gameObject == null) continue;

            if (isClient)
            {
                var entity = batch.Node.GetComponent<BoltEntity>();
                if (entity == null || !entity.isAttached) continue;

                var ev = StructureCraftingNodeAddIngredient.Create(GlobalTargets.OnlyServer, ReliabilityModes.ReliableOrdered);
                ev.Target = entity;
                ev.IngredientId = batch.ItemId;
                ev.Amount = batch.Amount;
                ev.Send();
            }
            else
            {
                batch.Node.TryAddIngredient(batch.ItemId, batch.Amount, false);
            }

            _sentInRun += batch.Amount;
        }

        if (Pending.Count == 0)
        {
            Report($"FinishWalls: done ({_sentInRun} item(s) applied).");
            _sentInRun = 0;
        }
    }

    private static void Report(string message)
    {
        _instance?.LoggerInstance.Msg(message);
        if (DebugConsole.Instance != null)
            DebugConsole.Instance.LogCommandInfo(message);
    }
}
