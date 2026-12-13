using System;
using System.IO;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Text;

namespace Atlantis.Core
{
    [Serializable, DataContract]
    public sealed class SaveData
    {
        public const int CurrentSchema = 7;
        private static readonly DataContractJsonSerializer HeaderReader = new(typeof(SchemaHeader));
        private static readonly DataContractJsonSerializer SaveReader = new(typeof(SaveData));
        private static readonly DataContractJsonSerializer LegacyMassReader = new(typeof(LegacyMassHeader));

        [DataContract]
        private sealed class SchemaHeader
        {
            [DataMember(IsRequired = true)]
            public int schemaVersion = 0;
        }

        [DataContract]
        private sealed class LegacyMassHeader
        {
            [DataMember]
            public LegacyMass excavation = null;
        }

        [DataContract]
        private sealed class LegacyMass
        {
            [DataMember(IsRequired = true)]
            public long sedimentGrams = 0;
            [DataMember(IsRequired = true)]
            public long depositedGrams = 0;
        }

        [DataMember(IsRequired = true)]
        public int schemaVersion;
        [DataMember(IsRequired = true)]
        public int contentVersion;
        [DataMember(IsRequired = true)]
        public string worldId;
        [DataMember(IsRequired = true)]
        public long saveSequence;
        [DataMember(IsRequired = true)]
        public double worldClock = -1;
        [DataMember(IsRequired = true)]
        public ExplorationSaveData exploration;
        [DataMember(IsRequired = true)]
        public ItemAmount[] campBank;
        [DataMember(IsRequired = true)]
        public NodeSaveData[] nodeStates;
        [DataMember(IsRequired = true)]
        public PlayerSaveData[] playerStates;
        [DataMember(IsRequired = true)]
        public CreatureSaveData[] creatureStates;
        [DataMember(IsRequired = true)]
        public RecoveryBagSaveData[] recoveryBags;
        [DataMember]
        public TutorialSaveData tutorial = new();
        // Optional: absent in older saves. Salvage ids that left the world (collected or delivered).
        [DataMember]
        public string[] recoveredSalvage;
        // Optional: absent before P3. Shared balance, boat cargo, team upgrades and salvage spawn points.
        [DataMember]
        public EconomySaveData economy;
        [DataMember(EmitDefaultValue = false)]
        public FleetSaveData fleet;
        // Optional: absent before P5. Shared points of interest, Atlantis clues and digs.
        [DataMember]
        public ExpeditionSaveData expedition;
        // Optional: absent before P5. Fixed salvage that was moved and dropped but not recovered.
        [DataMember]
        public SalvagePositionSaveData[] salvagePositions;
        // Optional: absent before P6. Operation goals already reached.
        [DataMember]
        public string[] goals;
        // Optional: absent before schema 3 (D01). Excavated ground and carried sediment.
        [DataMember(EmitDefaultValue = false)]
        public ExcavationSaveData excavation;
        [DataMember]
        public ExcavationSaveData[] excavationRegions;
        [DataMember(EmitDefaultValue = false)]
        public CutBarrierSaveData[] cutBarriers;
        [DataMember(EmitDefaultValue = false)]
        public SedimentProcessingSaveData sedimentProcessing;
        public bool MigratedFromVersionOne { get; private set; }
        public bool MigratedFromBeforeSchemaSix { get; private set; }
        public bool MigratedFromBeforeSchemaSeven { get; private set; }

        public static SaveData ParseJson(string json)
        {
            try
            {
                using var input = new MemoryStream(Encoding.UTF8.GetBytes(json));
                var header = (SchemaHeader)HeaderReader.ReadObject(input);
                if (header == null)
                    return null;
                if (header.schemaVersion > CurrentSchema)
                    return new SaveData { schemaVersion = header.schemaVersion };

                // Schema 3 has no independent carried/deposited ledger if the old layout cannot be applied.
                if (header.schemaVersion == 3)
                {
                    input.Position = 0;
                    LegacyMassReader.ReadObject(input);
                }
                // Required fields distinguish missing values from valid values such as stock 0.
                input.Position = 0;
                var save = (SaveData)SaveReader.ReadObject(input);
                if (save != null)
                    save.sedimentProcessing = SedimentProcessingSaveData.NormalizeEmptyBlocks(save.sedimentProcessing);
                return save;
            }
            catch (SerializationException error)
            {
                throw new InvalidDataException("Invalid save schema.", error);
            }
        }

        public static SaveData Migrate(SaveData data)
        {
            switch (data?.schemaVersion)
            {
                case 1:
                    data.tutorial = new TutorialSaveData();
                    data.MigratedFromVersionOne = true;
                    goto case 3;
                case 2:
                case 3:
                    if (!ExcavationState.IsEmpty(data.excavation))
                    {
                        var old = data.excavation;
                        if (data.playerStates?.Length != 1 || data.playerStates[0] == null ||
                            old.sedimentGrams < 0 || old.depositedGrams < 0 || old.dispersedGrams < 0)
                            return null;
                        try
                        {
                            old.removedGrams = checked(old.sedimentGrams + old.depositedGrams + old.dispersedGrams);
                        }
                        catch (OverflowException)
                        {
                            return null;
                        }
                        data.playerStates[0].sediment = new SedimentSaveData
                        {
                            carriedGrams = old.sedimentGrams, depositedGrams = old.depositedGrams,
                            dispersedGrams = old.dispersedGrams
                        };
                        old.sedimentGrams = old.depositedGrams = 0;
                        data.excavationRegions = new[] { old };
                    }
                    data.excavation = null;
                    goto case 4;
                case 4:
                case 5:
                    data.MigratedFromBeforeSchemaSix = true;
                    goto case 6;
                case 6:
                    data.MigratedFromBeforeSchemaSeven = true;
                    data.schemaVersion = CurrentSchema;
                    return data;
                case CurrentSchema:
                    return data;
                default:
                    return null;
            }
        }
    }

    [Serializable, DataContract]
    public sealed class FleetSaveData
    {
        [DataMember(IsRequired = true)]
        public FleetCreatureSaveData[] creatures;
        [DataMember(EmitDefaultValue = false)]
        public DigAreaSaveData[] areas;
    }

    [Serializable, DataContract]
    public sealed class DigAreaSaveData
    {
        [DataMember(IsRequired = true)] public string id;
        [DataMember(IsRequired = true)] public int number;
        [DataMember(IsRequired = true)] public string regionId;
        [DataMember(IsRequired = true)] public float x;
        [DataMember(IsRequired = true)] public float z;
        [DataMember(IsRequired = true)] public float sizeX;
        [DataMember(IsRequired = true)] public float sizeZ;
        [DataMember(EmitDefaultValue = false)] public bool completionNotified;
    }

    [Serializable, DataContract]
    public sealed class FleetCreatureSaveData
    {
        [DataMember(IsRequired = true)]
        public string id;
        [DataMember(IsRequired = true)]
        public string speciesId;
        [DataMember(IsRequired = true)]
        public int number;
        [DataMember(EmitDefaultValue = false)]
        public int level;
        [DataMember(EmitDefaultValue = false)]
        public SavePosition position;
        [DataMember(EmitDefaultValue = false)]
        public float yaw;
        [DataMember(EmitDefaultValue = false)]
        public int state;
        [DataMember(EmitDefaultValue = false)]
        public string areaId;
        [DataMember(EmitDefaultValue = false)]
        public string digRegionId;
        [DataMember(EmitDefaultValue = false)]
        public SavePosition digTarget;
        [DataMember(EmitDefaultValue = false)] public WhalePhase whalePhase;
        [DataMember(EmitDefaultValue = false)] public string targetDiggerId;
        [DataMember(EmitDefaultValue = false)] public bool autoHaul;
        [DataMember(EmitDefaultValue = false)] public bool autoHaulRound;
    }

    [Serializable, DataContract]
    public sealed class SavePosition
    {
        [DataMember(IsRequired = true)]
        public float x;
        [DataMember(IsRequired = true)]
        public float y;
        [DataMember(IsRequired = true)]
        public float z;

        public bool IsFinite => float.IsFinite(x) && float.IsFinite(y) && float.IsFinite(z);
    }

    [Serializable, DataContract]
    public sealed class NodeSaveData
    {
        [DataMember(IsRequired = true)]
        public string nodeId;
        [DataMember(IsRequired = true)]
        public int stock = -1;
    }

    [Serializable, DataContract]
    public sealed class PlayerSaveData
    {
        [DataMember(EmitDefaultValue = false)]
        public string selectedTool;
        [DataMember]
        public SedimentSaveData sediment;
        [DataMember(EmitDefaultValue = false)]
        public CompanionSedimentSaveData[] companionSediment;
        [DataMember(IsRequired = true)]
        public string stablePlayerId;
        [DataMember(IsRequired = true)]
        public SavePosition checkpoint;
        [DataMember(IsRequired = true)]
        public ItemAmount[] bag;
        [DataMember(IsRequired = true)]
        public ItemAmount[] atRisk;
        [DataMember(IsRequired = true)]
        public string[] equipment;
        [DataMember(IsRequired = true)]
        public string[] plans;
        [DataMember(IsRequired = true)]
        public int toolTier;
        [DataMember(IsRequired = true)]
        public int bagCapacity;
        [DataMember(IsRequired = true)]
        public float oxygenCapacity;
        [DataMember(IsRequired = true)]
        public float safeDepth;
    }

    [Serializable, DataContract]
    public sealed class CreatureSaveData
    {
        [DataMember(IsRequired = true)]
        public string creatureId;
        [DataMember(IsRequired = true)]
        public string ownerId;
        [DataMember(IsRequired = true)]
        public string[] equipped;
    }

    [Serializable, DataContract]
    public sealed class RecoveryBagSaveData
    {
        [DataMember(IsRequired = true)]
        public string id;
        [DataMember(IsRequired = true)]
        public SavePosition position;
        [DataMember(IsRequired = true)]
        public ItemAmount[] resources;
        [DataMember(IsRequired = true)]
        public double createdAt;
    }
}
