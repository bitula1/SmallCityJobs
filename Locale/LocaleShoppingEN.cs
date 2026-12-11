using Colossal;
using Microsoft.Win32;
using System.Collections.Generic;

namespace BitulaMod.Locale {
    public class LocaleShoppingEN : IDictionarySource {
        private readonly Setting m_Setting;

        public LocaleShoppingEN(Setting setting) {
            m_Setting = setting;
        }

        public IEnumerable<KeyValuePair<string, string>> ReadEntries(
            IList<IDictionaryEntryError> errors, Dictionary<string, int> indexCounts) {

            indexCounts["BitulaMod.LIFEPATH_StartShopResource"] = 3;
            indexCounts["BitulaMod.LIFEPATH_GoToShop"] = 1;
            indexCounts["BitulaMod.LIFEPATH_ShopOnline"] = 1;
            indexCounts["BitulaMod.LIFEPATH_ShopNoResource"] = 1;
            indexCounts["BitulaMod.LIFEPATH_ShopNoMoney"] = 1;
            indexCounts["BitulaMod.LIFEPATH_ShopNoPath"] = 1;
            indexCounts["BitulaMod.LIFEPATH_ShopDoesNotExist"] = 1;
            indexCounts["BitulaMod.LIFEPATH_ShopDestinationUnavailable"] = 1;
            indexCounts["BitulaMod.LIFEPATH_ResourceBought"] = 1;
            indexCounts["BitulaMod.LIFEPATH_NoShoppingNeed"] = 3;
            indexCounts["BitulaMod.LIFEPATH_ShoppingTryEnd"] = 3;
            indexCounts["BitulaMod.LIFEPATH_NoConvenienceFoodShop"] = 3;
            indexCounts["BitulaMod.LIFEPATH_NoFurnitureShop"] = 3;
            indexCounts["BitulaMod.LIFEPATH_NoVehiclesShop"] = 3;
            indexCounts["BitulaMod.LIFEPATH_NoPetrochemicalsShop"] = 3;
            indexCounts["BitulaMod.LIFEPATH_NoOreShop"] = 3;
            indexCounts["BitulaMod.LIFEPATH_NoPlasticsShop"] = 3;
            indexCounts["BitulaMod.LIFEPATH_NoElectronicsShop"] = 3;
            indexCounts["BitulaMod.LIFEPATH_NoSoftwareShop"] = 3;
            indexCounts["BitulaMod.LIFEPATH_NoChemicalsShop"] = 3;
            indexCounts["BitulaMod.LIFEPATH_NoPharmaceuticalsShop"] = 3;
            indexCounts["BitulaMod.LIFEPATH_NoBeveragesShop"] = 3;
            indexCounts["BitulaMod.LIFEPATH_NoTextilesShop"] = 3;
            indexCounts["BitulaMod.LIFEPATH_NoTelecomShop"] = 3;
            indexCounts["BitulaMod.LIFEPATH_NoFinancialShop"] = 3;
            indexCounts["BitulaMod.LIFEPATH_NoMediaShop"] = 3;
            indexCounts["BitulaMod.LIFEPATH_ShoppingAlreadyDone"] = 3;
            indexCounts["BitulaMod.LIFEPATH_ShoppingInsufficientFunds"] = 3;

            return new Dictionary<string, string> {
                { m_Setting.GetOptionTabLocaleID("Shopping"), "Shopping" },
                { m_Setting.GetOptionGroupLocaleID("Shopping"), "Shopping" },

                { m_Setting.GetOptionLabelLocaleID(nameof(Setting.NormalShopping)), "Normal Shopping" },
                { m_Setting.GetOptionDescLocaleID(nameof(Setting.NormalShopping)), "Enables more realistic individual shopping behavior for citizens. Vanilla shopping behavior is gradually restored as the city grows, according to the configured milestone increment." },
                { m_Setting.GetOptionLabelLocaleID(nameof(Setting.ShoppingIntervalMin)), "Minimum shopping duration" },
                { m_Setting.GetOptionDescLocaleID(nameof(Setting.ShoppingIntervalMin)), "Sets the minimum percentage of the available shopping time that citizens spend shopping." },
                { m_Setting.GetOptionLabelLocaleID(nameof(Setting.ShoppingIntervalMax)), "Maximum shopping duration" },
                { m_Setting.GetOptionDescLocaleID(nameof(Setting.ShoppingIntervalMax)), "Sets the maximum percentage of the available shopping time that citizens spend shopping." },
                { m_Setting.GetOptionLabelLocaleID(nameof(Setting.PhysicalVirtualShopping)), "Physical shopping" },
                { m_Setting.GetOptionDescLocaleID(nameof(Setting.PhysicalVirtualShopping)), "Allows citizens using Small City shopping behavior to physically visit stores when purchasing virtual goods instead of automatically buying them remotely." },
                { m_Setting.GetOptionLabelLocaleID(nameof(Setting.ShoppingMaxFailedAttempts)), "Shopping attempts" },
                { m_Setting.GetOptionDescLocaleID(nameof(Setting.ShoppingMaxFailedAttempts)), "Maximum unsuccessful shopping attempts per day. The counter resets after a successful purchase or at the beginning of a new day." },

                { "BitulaMod.LIFEPATH_StartShopResource:0", "Time to do a little shopping. There's always something we need at home." },
                { "BitulaMod.LIFEPATH_StartShopResource:1", "Let's see if I can cross a few things off my shopping list today." },
                { "BitulaMod.LIFEPATH_StartShopResource:2", "I think it's about time I went out to pick up a few things." },
                { "BitulaMod.LIFEPATH_LINK_StartShopResource", "I need to buy {0}." },
                { "BitulaMod.LIFEPATH_GoToShop:0", "I found a store that has what I need. Let's go to {LINK_1}." },
                { "BitulaMod.LIFEPATH_ShopOnline:0", "I ordered it online instead." },
                { "BitulaMod.LIFEPATH_ShopNoResource:0", "The store didn't have enough in stock." },
                { "BitulaMod.LIFEPATH_ShopNoMoney:0", "I couldn't afford it." },
                { "BitulaMod.LIFEPATH_ShopNoPath:0", "I couldn't find a store I could reach in time." },
                { "BitulaMod.LIFEPATH_ShopDoesNotExist:0", "I couldn't find a store selling what I wanted." },
                { "BitulaMod.LIFEPATH_ShopDestinationUnavailable:0", "I found a store, but it's no longer available." },
                { "BitulaMod.LIFEPATH_ResourceBought:0", "I bought something. {LINK_NAME_1}" },
                { "BitulaMod.LIFEPATH_LINK_ResourceBought", "I bought {0} units of {1} for ₡{2}." },
                { "BitulaMod.LIFEPATH_NoShoppingNeed:0", "I checked the shopping list. Nothing on it. That's a first!" },
                { "BitulaMod.LIFEPATH_NoShoppingNeed:1", "My wallet can relax today. We actually have everything we need." },
                { "BitulaMod.LIFEPATH_NoShoppingNeed:2", "The shops will have to survive without me today. Our cupboards are well stocked." },
                { "BitulaMod.LIFEPATH_ShoppingTryEnd:0", "I've searched enough shops for one day. Maybe tomorrow I'll have better luck." },
                { "BitulaMod.LIFEPATH_ShoppingTryEnd:1", "My shopping list is still full, but my patience has officially run out." },
                { "BitulaMod.LIFEPATH_ShoppingTryEnd:2", "If finding what I need is this much work, I think I'll just go home." },
                { "BitulaMod.LIFEPATH_NoConvenienceFoodShop:0", "I was hoping to grab something quick to eat, but nobody around here sells convenience food." },
                { "BitulaMod.LIFEPATH_NoConvenienceFoodShop:1", "So much for an easy dinner. Looks like I'll have to cook something myself." },
                { "BitulaMod.LIFEPATH_NoConvenienceFoodShop:2", "What I wouldn't give for a little grocery store selling ready-made food around here!" },
                { "BitulaMod.LIFEPATH_NoFurnitureShop:0", "My old furniture has seen better days, but there's nowhere around here to buy replacements." },
                { "BitulaMod.LIFEPATH_NoFurnitureShop:1", "I had plans to make my home a little cozier. Unfortunately, there's not a furniture store in sight." },
                { "BitulaMod.LIFEPATH_NoFurnitureShop:2", "That wobbly old chair will have to survive a little longer. I couldn't find a furniture shop." },
                { "BitulaMod.LIFEPATH_NoVehiclesShop:0", "I've been dreaming of a new set of wheels, but nobody around here sells vehicles." },
                { "BitulaMod.LIFEPATH_NoVehiclesShop:1", "Apparently buying a car around here is easier said than done. Not a single dealership in sight!" },
                { "BitulaMod.LIFEPATH_NoVehiclesShop:2", "So much for getting my own ride. This town could really use a vehicle dealership." },
                { "BitulaMod.LIFEPATH_NoPetrochemicalsShop:0", "I need some fuel, but there doesn't seem to be anywhere nearby that sells it." },
                { "BitulaMod.LIFEPATH_NoPetrochemicalsShop:1", "A filling station would certainly make life easier around here." },
                { "BitulaMod.LIFEPATH_NoPetrochemicalsShop:2", "Finding fuel shouldn't be an adventure, but apparently it is in this town." },
                { "BitulaMod.LIFEPATH_NoOreShop:0", "I needed some mineral materials, but couldn't find anyone selling them." },
                { "BitulaMod.LIFEPATH_NoOreShop:1", "My little project will have to wait. Nobody around here seems to sell the minerals I need." },
                { "BitulaMod.LIFEPATH_NoOreShop:2", "You'd think finding a mineral supplier would be simple enough. Apparently not!" },
                { "BitulaMod.LIFEPATH_NoPlasticsShop:0", "I wanted to pick up some plastic goods, but couldn't find a suitable shop." },
                { "BitulaMod.LIFEPATH_NoPlasticsShop:1", "A few new household containers would have been useful. Too bad nobody sells them around here." },
                { "BitulaMod.LIFEPATH_NoPlasticsShop:2", "Plastic products are supposed to be everywhere these days. Everywhere except here, apparently." },
                { "BitulaMod.LIFEPATH_NoElectronicsShop:0", "I was hoping to buy some new gadgets, but there's no electronics store around here." },
                { "BitulaMod.LIFEPATH_NoElectronicsShop:1", "My old electronics are practically antiques by now. Unfortunately, there's nowhere to replace them." },
                { "BitulaMod.LIFEPATH_NoElectronicsShop:2", "Living here sometimes feels like living in the last century. Not an electronics shop in sight!" },
                { "BitulaMod.LIFEPATH_NoSoftwareShop:0", "I needed some new software, but couldn't find a local business selling it." },
                { "BitulaMod.LIFEPATH_NoSoftwareShop:1", "My computer could use an upgrade, if only someone around here sold software." },
                { "BitulaMod.LIFEPATH_NoSoftwareShop:2", "Apparently the digital revolution hasn't quite reached this town yet." },
                { "BitulaMod.LIFEPATH_NoChemicalsShop:0", "I needed some household chemicals, but couldn't find a shop selling them." },
                { "BitulaMod.LIFEPATH_NoChemicalsShop:1", "My cleaning supplies are running low, and there's nowhere nearby to replenish them." },
                { "BitulaMod.LIFEPATH_NoChemicalsShop:2", "That spring cleaning might have to wait until someone opens a suitable shop around here." },
                { "BitulaMod.LIFEPATH_NoPharmaceuticalsShop:0", "I wanted to pick up some medicine, but there isn't a pharmacy nearby." },
                { "BitulaMod.LIFEPATH_NoPharmaceuticalsShop:1", "My medicine cabinet needs restocking. This town could really use a pharmacy." },
                { "BitulaMod.LIFEPATH_NoPharmaceuticalsShop:2", "I certainly hope I don't catch a cold anytime soon. There's nowhere around here to buy medicine." },
                { "BitulaMod.LIFEPATH_NoBeveragesShop:0", "I was hoping to pick up something nice to drink, but couldn't find a shop selling beverages." },
                { "BitulaMod.LIFEPATH_NoBeveragesShop:1", "A refreshing drink would have been lovely. Looks like it's tap water again." },
                { "BitulaMod.LIFEPATH_NoBeveragesShop:2", "All I wanted was something to quench my thirst. Apparently that's too much to ask around here." },
                { "BitulaMod.LIFEPATH_NoTextilesShop:0", "My wardrobe could use something new, but there isn't a clothing shop around here." },
                { "BitulaMod.LIFEPATH_NoTextilesShop:1", "These old clothes will have to last another season. Nobody nearby sells anything new to wear." },
                { "BitulaMod.LIFEPATH_NoTextilesShop:2", "Fashion trends come and go, but apparently the clothing stores haven't arrived yet." },
                { "BitulaMod.LIFEPATH_NoTelecomShop:0", "I wanted to sort out my phone service, but couldn't find a telecommunications provider." },
                { "BitulaMod.LIFEPATH_NoTelecomShop:1", "Staying connected would be much easier if this town had a telecom business." },
                { "BitulaMod.LIFEPATH_NoTelecomShop:2", "It's the age of communication, yet I can't even find somewhere to arrange a phone subscription." },
                { "BitulaMod.LIFEPATH_NoFinancialShop:0", "I had some financial matters to take care of, but couldn't find a suitable business." },
                { "BitulaMod.LIFEPATH_NoFinancialShop:1", "A local bank would certainly come in handy. Managing money shouldn't be this inconvenient." },
                { "BitulaMod.LIFEPATH_NoFinancialShop:2", "My financial plans will have to wait until this town gets some proper banking services." },
                { "BitulaMod.LIFEPATH_NoMediaShop:0", "I wanted to find something new to read or watch, but couldn't find a media shop." },
                { "BitulaMod.LIFEPATH_NoMediaShop:1", "I've had enough of reading the same old stories. Too bad nobody around here sells anything new." },
                { "BitulaMod.LIFEPATH_NoMediaShop:2", "A bookstore or somewhere selling media would certainly brighten up life in this town." },
                { "BitulaMod.LIFEPATH_ShoppingAlreadyDone:0", "Looks like someone in my household has already taken care of the shopping." },
                { "BitulaMod.LIFEPATH_ShoppingAlreadyDone:1", "Someone at home has already stocked up. No need to keep looking for shops." },
                { "BitulaMod.LIFEPATH_ShoppingAlreadyDone:2", "It seems we've got everything we need for now. I can stop looking for shops." },
                { "BitulaMod.LIFEPATH_ShoppingInsufficientFunds:0", "I'd better stop looking for shops. We don't have enough money to spare." },
                { "BitulaMod.LIFEPATH_ShoppingInsufficientFunds:1", "Shopping will have to wait until our finances improve." },
                { "BitulaMod.LIFEPATH_ShoppingInsufficientFunds:2", "Money is a little tight right now. Time to give up on shopping for today." },
            };
        }
        public void Unload() {
        }
    }
}