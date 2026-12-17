using System;
using System.ComponentModel;

namespace MiyakoCarryService.Client.Enums
{
    [Flags]
    public enum EBlockItemType
    {
        [Description("Ammo")]
        Ammo = 1 << 0,
        [Description("Barter items")]
        Barter = 1 << 1,
        [Description("Containers")]
        Container = 1 << 2,
        [Description("Food and drink")]
        Food = 1 << 3,
        [Description("Backpacks")]
        Backpack = 1 << 4,
        [Description("Glasses and goggles")]
        Goggles = 1 << 5,
        [Description("Pockets (no effect)")]
        Rig = 1 << 6,
        [Description("Armour and helmets")]
        Armor = 1 << 7,
        [Description("Headsets")]
        Headphone = 1 << 8,
        [Description("Chest rigs and other gear")]
        TacticalVest = 1 << 9,
        [Description("Grenades")]
        Grenade = 1 << 10,
        [Description("Info items")]
        Info = 1 << 11,
        [Description("Keys and keycards")]
        Keys = 1 << 12,
        [Description("Melee weapons")]
        Knife = 1 << 13,
        [Description("Magazines")]
        Magazine = 1 << 14,
        [Description("Medical")]
        Meds = 1 << 15,
        [Description("Weapon parts")]
        Mod = 1 << 16,
        [Description("Special equipment")]
        Special = 1 << 17,
        [Description("Weapons")]
        Weapon = 1 << 18,
        [Description("Other (money, unclassified)")]
        Other = 1 << 19,
        [Description("Select/deselect all")]
        All = Ammo | Barter | Container | Food | Backpack | Goggles | Rig | Armor | Headphone | TacticalVest | Grenade | Info | Keys | Knife | Magazine | Meds | Mod | Special | Weapon | Other
    }
}
