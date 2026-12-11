using BitulaMod.Components;
using Game.Citizens;
using Game.Economy;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using static UnityEngine.InputSystem.InputRemoting;

namespace BitulaMod.SmallCity {
    public struct SCShopping : ISCFeature<SCShopping> {
        private SCCommon m_Common;
        private bool m_NormalShopping;
        private int m_ShoppingIntervalMin;
        private int m_ShoppingIntervalMax;
        private bool m_PhysicalVirtualShopping;
        private int m_ShoppingMaxFailedAttempts;
        private ComponentLookup<CmpShoppingStart> m_ShoppingStarts;
        private ComponentLookup<CmpShoppingAttempts> m_ShoppingAttempts;
        private SCInfo<SCBuildingsInfo> m_Building;
        private SCInfo<SCTravelInfo> m_Travel;
        private SCInfo<SCResourceInfo> m_Resource;
        private SCInfo<SCHouseholdInfo> m_Household;
        private SCInfo<SCShoppingInfo> m_ShoppingInfo;

        [ReadOnly]
        public ComponentLookup<CmpShopFound> m_ShopFound;
        [ReadOnly]
        public ComponentLookup<CmpShopResourceFound> m_ShopResourceFound;
        public SCCommon Common {
            get => m_Common;
            set => m_Common = value;
        }
        public SCShopping Create(ref SystemState state, in SCCommon common) {

            return new SCShopping {
                m_Common = common,
                m_NormalShopping = Mod.Settings.NormalShopping,
                m_ShoppingIntervalMin = Mod.Settings.ShoppingIntervalMin,
                m_ShoppingIntervalMax = Mod.Settings.ShoppingIntervalMax,
                m_PhysicalVirtualShopping = Mod.Settings.PhysicalVirtualShopping,
                m_ShoppingMaxFailedAttempts = Mod.Settings.ShoppingMaxFailedAttempts,
                m_Building = SCInfo<SCBuildingsInfo>.Create(ref state),
                m_Travel = SCInfo<SCTravelInfo>.Create(ref state),
                m_Resource = SCInfo<SCResourceInfo>.Create(ref state),
                m_Household = SCInfo<SCHouseholdInfo>.Create(ref state),
                m_ShoppingInfo = SCInfo<SCShoppingInfo>.Create(ref state),
                m_ShoppingStarts = state.GetComponentLookup<CmpShoppingStart>(true),
                m_ShoppingAttempts = state.GetComponentLookup<CmpShoppingAttempts>(true),
                m_ShopFound = state.GetComponentLookup<CmpShopFound>(true),
                m_ShopResourceFound = state.GetComponentLookup<CmpShopResourceFound>(true),
            };
        }

        public SCShopping Create() {
            return new SCShopping {
                m_NormalShopping = Mod.Settings.NormalShopping,
                m_ShoppingIntervalMin = Mod.Settings.ShoppingIntervalMin,
                m_ShoppingIntervalMax = Mod.Settings.ShoppingIntervalMax,
            };
        }

        public bool IsSmallCityBehaviour(Entity citizen) {
            return m_Common.IsSmallCityBehaviour(citizen);
        }

        public bool IsNormalShopping(Entity citizen) {
            return m_Common.IsSmallCityBehaviour(citizen) && m_NormalShopping;
        }

        public bool HasShoppingStart(Entity citizen) {
            return m_ShoppingStarts.HasComponent(citizen);
        }

        public bool HasShoppingSchedule(Entity citizenEntity) {
            if (citizenEntity == Entity.Null || !m_ShoppingStarts.HasComponent(citizenEntity)
                || !m_Common.IsSmallCityBehaviour(citizenEntity) || !m_NormalShopping)
                return false;

            CmpShoppingStart shopping = m_ShoppingStarts[citizenEntity];
            uint currentFrame = m_Common.GetSimulationFrame();

            return shopping.m_EndFrame != 0 &&
                   shopping.m_StartFrame <= currentFrame &&
                   shopping.m_EndFrame > currentFrame;
        }

        public bool CantBuyResourceIn(Entity citizen, Entity building) {
            return m_Building.Get().IsInBuilding(citizen, building) &&
                m_Travel.Get().TryGetPurpose(citizen, Purpose.Shopping, out TravelPurpose purpose) &&
                m_Building.Get().HasNoResource(building, purpose.m_Resource);
        }

        public void SetShopFound(Entity citizen, bool value) {            
            m_Common.AddOrSetCmp(citizen, new CmpShopFound { m_Value = value });
        }

        public void SetShopResourceFound(Entity citizen, bool value) {            
            m_Common.AddOrSetCmp(citizen, new CmpShopResourceFound { m_Value = value });
        }

        public bool IsShopFound(Entity citizen) {
            return m_ShopFound.TryGetComponent(citizen, out var cmp) && cmp.m_Value;
        }

        public bool IsShopResourceFound(Entity citizen) {
            return m_ShopResourceFound.TryGetComponent(citizen, out var cmp) && cmp.m_Value;
        }

        public bool CanShop(Entity citizen, Resource resource) {
            if (m_NormalShopping && !m_ShoppingInfo.Get().IsAttemptActive(citizen) && !m_Common.IsIdle(citizen))
                return false;

            if (EndOfAttempts(citizen))
                return false;

            if (resource == Resource.NoResource) {
                if (IsNormalShopping(citizen) && m_ShoppingInfo.Get().IsAttemptActive(citizen)) {
                    if (m_Household.Get().HasHouseholdResources(citizen)) {
                        CancelShoppingAttempts(citizen, CustomEventType.ShoppingAlreadyDone);
                        return false;
                    }

                    if (m_Household.Get().TryGetSpendableMoney(citizen, out int money) &&
                        money < BitulaMod.Override.HouseholdBehaviorSystem.kMinimumShoppingMoney) {
                        CancelShoppingAttempts(citizen, CustomEventType.ShoppingInsufficientFunds);
                        return false;
                    }
                }
                uint day = m_Common.GetDay(citizen);

                bool hasFailedAttempts =
                    m_ShoppingAttempts.TryGetComponent(citizen, out var attempts) &&
                    attempts.m_Day == day &&
                    attempts.m_TryCount > 0;

                if (!hasFailedAttempts && m_Household.Get().HasHouseholdResources(citizen)) {
                    SetAttemptActive(citizen, false);
                    m_Common.SetHint(EventHint.SendThenWatchEvent);
                    m_Common.SetEventToWatch(CustomEventType.StartShopResource);
                    m_Common.Send(citizen, CustomEventType.NoShoppingNeed);
                }

                return false;
            }

            SetAttemptActive(citizen, true);

            m_Common.SetEventToWatch(CustomEventType.NoConvenienceFoodShop);
            m_Common.SetEventToWatch(CustomEventType.NoFurnitureShop);
            m_Common.SetEventToWatch(CustomEventType.NoVehiclesShop);
            m_Common.SetEventToWatch(CustomEventType.NoPetrochemicalsShop);
            m_Common.SetEventToWatch(CustomEventType.NoOreShop);
            m_Common.SetEventToWatch(CustomEventType.NoPlasticsShop);
            m_Common.SetEventToWatch(CustomEventType.NoElectronicsShop);
            m_Common.SetEventToWatch(CustomEventType.NoSoftwareShop);
            m_Common.SetEventToWatch(CustomEventType.NoChemicalsShop);
            m_Common.SetEventToWatch(CustomEventType.NoPharmaceuticalsShop);
            m_Common.SetEventToWatch(CustomEventType.NoBeveragesShop);
            m_Common.SetEventToWatch(CustomEventType.NoTextilesShop);
            m_Common.SetEventToWatch(CustomEventType.NoTelecomShop);
            m_Common.SetEventToWatch(CustomEventType.NoFinancialShop);
            m_Common.SetEventToWatch(CustomEventType.NoMediaShop);
            m_Common.SetEventToWatch(CustomEventType.ShopDoesNotExist);
            m_Common.SetEventToWatch(CustomEventType.ShopNoResource);
            m_Common.SetEventToWatch(CustomEventType.ShopNoPath);
            m_Common.SetEventToWatch(CustomEventType.ShopDestinationUnavailable);
            m_Common.SetEventToWatch(CustomEventType.ShopNoMoney);
            m_Common.SetHint(EventHint.CounterWatchEvent);
            m_Common.SetHint(EventHint.DirectPreviousMessage);
            m_Common.SetWatchHint(EventHint.WatchEvent);
            m_Common.Send(citizen, CustomEventType.StartShopResource);

            return true;
        }

        private void CancelShoppingAttempts(Entity citizen, CustomEventType eventType) {
            ResetAttempts(citizen);
            m_Common.Send(citizen, eventType);
        }

        public void SetAttemptActive(Entity citizen, bool active) {
            if (m_ShoppingAttempts.TryGetComponent(citizen, out var attempts)) {
                attempts.m_Active = active;
                m_Common.AddCmp(citizen, attempts);
                return;
            }

            if (!active)
                return;

            m_Common.AddCmp(citizen, new CmpShoppingAttempts {
                m_Day = m_Common.GetDay(citizen),
                m_TryCount = 0,
                m_Active = true
            });
        }

        public bool IsValidPayer(Entity citizen, Entity payer, out byte saleFlags) {
            saleFlags = 0;

            if (!IsSmallCityBehaviour(citizen) || !m_NormalShopping)
                return false;

            if (!m_ShoppingStarts.TryGetComponent(citizen, out CmpShoppingStart shopping) ||
                !shopping.m_PurchaseMade)
                return false;

            if (!m_Household.Get().TryGetHousehold(citizen, out Entity household) ||
                household != payer)
                return false;

            if (!m_Resource.Get().HasResourceBuffer(payer))
                return false;

            saleFlags = shopping.m_SaleFlags;
            return true;
        }

        public void SetShoppingStart(Entity citizen, Entity seller, byte saleFlags) {
            if (m_Common.IsSmallCityBehaviour(citizen) && m_NormalShopping) {
                uint startFrame = m_Common.GetSimulationFrame();
                uint lastPossibleFrame = m_Common.GetLastPossibleFrame(citizen);
                CmpShoppingStart component = new CmpShoppingStart {
                    m_StartFrame = startFrame,
                    m_EndFrame = ShoppingEndFrame(citizen, lastPossibleFrame, startFrame),
                    m_PurchaseMade = false,
                    m_SaleFlags = saleFlags
                };
                if (m_ShoppingStarts.HasComponent(citizen))
                    m_Common.SetCmp(citizen, component);
                else
                    m_Common.AddCmp(citizen, component);
                SetAttemptActive(citizen, false);
            }

            Entity destination = m_Building.Get().GetBuilding(seller);
            m_Common.Send(citizen, CustomEventType.GoToShop, destination);
        }

        public void PrintOutOfAttempts(Entity citizen) {
            m_Common.SetHint(EventHint.SendThenWatchEvent);
            m_Common.SetEventToWatch(CustomEventType.StartShopResource);
            m_Common.Send(citizen, CustomEventType.ShoppingTryEnd);
        }

        public void SetShoppingAttempts(Entity citizen) {
            if (!m_Common.IsSmallCityBehaviour(citizen) || !m_NormalShopping)
                return;

            uint day = m_Common.GetDay(citizen);

            CmpShoppingAttempts attempts = m_ShoppingAttempts.HasComponent(citizen)
                ? m_ShoppingAttempts[citizen]
                : default;

            if (attempts.m_Day != day) {
                attempts.m_Day = day;
                attempts.m_TryCount = 0;
            }

            if (attempts.m_TryCount < m_ShoppingMaxFailedAttempts) {
                attempts.m_TryCount++;

                if (attempts.m_TryCount == m_ShoppingMaxFailedAttempts) {
                    attempts.m_Active = false;
                    PrintOutOfAttempts(citizen);
                }
            }

            m_Common.AddCmp(citizen, attempts);
        }

        public void SetShoppingAttempts(Entity citizen, bool isShopOnline, bool hasAffordableAmount) {
            if (!hasAffordableAmount) {
                SetShoppingAttempts(citizen, CustomEventType.ShopNoMoney);
            } else if (isShopOnline) {
                m_Common.Send(citizen, CustomEventType.ShopOnline);
            }
        }

        public void SetShoppingAttempts(Entity citizen, Resource resource, bool staleDestination) {
            CustomEventType eventType;

            if (!IsShopFound(citizen)) {
                switch (resource) {
                    case Resource.ConvenienceFood:
                        eventType = CustomEventType.NoConvenienceFoodShop;
                        break;
                    case Resource.Furniture:
                        eventType = CustomEventType.NoFurnitureShop;
                        break;
                    case Resource.Vehicles:
                        eventType = CustomEventType.NoVehiclesShop;
                        break;
                    case Resource.Petrochemicals:
                        eventType = CustomEventType.NoPetrochemicalsShop;
                        break;
                    case Resource.Ore:
                        eventType = CustomEventType.NoOreShop;
                        break;
                    case Resource.Plastics:
                        eventType = CustomEventType.NoPlasticsShop;
                        break;
                    case Resource.Electronics:
                        eventType = CustomEventType.NoElectronicsShop;
                        break;
                    case Resource.Software:
                        eventType = CustomEventType.NoSoftwareShop;
                        break;
                    case Resource.Chemicals:
                        eventType = CustomEventType.NoChemicalsShop;
                        break;
                    case Resource.Pharmaceuticals:
                        eventType = CustomEventType.NoPharmaceuticalsShop;
                        break;
                    case Resource.Beverages:
                        eventType = CustomEventType.NoBeveragesShop;
                        break;
                    case Resource.Textiles:
                        eventType = CustomEventType.NoTextilesShop;
                        break;
                    case Resource.Telecom:
                        eventType = CustomEventType.NoTelecomShop;
                        break;
                    case Resource.Financial:
                        eventType = CustomEventType.NoFinancialShop;
                        break;
                    case Resource.Media:
                        eventType = CustomEventType.NoMediaShop;
                        break;
                    default:
                        eventType = CustomEventType.ShopDoesNotExist;
                        break;
                }
            } else if (!IsShopResourceFound(citizen))
                eventType = CustomEventType.ShopNoResource;
            else if (staleDestination)
                eventType = CustomEventType.ShopDestinationUnavailable;
            else
                eventType = CustomEventType.ShopNoPath;

            SetShoppingAttempts(citizen, eventType);
        }

        public void SetShoppingAttempts(Entity citizen, CustomEventType eventType) {
            PrintShoppingFailure(citizen, eventType);
            SetShoppingAttempts(citizen);
        }

        public void ResetAttempts(Entity citizen) {
            if (!m_Common.IsSmallCityBehaviour(citizen) || !m_NormalShopping)
                return;

            m_Common.AddCmp(citizen, new CmpShoppingAttempts {
                m_Day = m_Common.GetDay(citizen),
                m_TryCount = 0
            });
        }

        public void ResetAttempts(Entity household, Entity seller, Resource resource, int amount, int moneySpent) {
            Entity citizen = PrintResourceBought(household, seller, resource, amount, moneySpent);

            if (citizen != Entity.Null)
                ResetAttempts(citizen);
        }

        public bool EndOfAttempts(Entity citizen) {
            if (!m_Common.IsSmallCityBehaviour(citizen) || !m_NormalShopping)
                return false;

            if (!m_ShoppingAttempts.HasComponent(citizen))
                return false;

            CmpShoppingAttempts attempts = m_ShoppingAttempts[citizen];
            uint day = m_Common.GetDay(citizen);

            bool ended = attempts.m_Day == day &&
             attempts.m_TryCount >= m_ShoppingMaxFailedAttempts;

            if (ended)
                SetAttemptActive(citizen, false);

            return ended;
        }



        public uint GetShoppingStartFrame(Entity citizen) {
            if (!m_ShoppingStarts.HasComponent(citizen))
                return 0;

            return m_ShoppingStarts[citizen].m_StartFrame;
        }

        public uint GetShoppingEndFrame(Entity citizen) {
            if (!m_ShoppingStarts.HasComponent(citizen))
                return 0;

            return m_ShoppingStarts[citizen].m_EndFrame;
        }

        private uint ShoppingEndFrame(Entity citizen, uint lastPossibleFrame, uint startFrame) {
            if (startFrame == 0 || lastPossibleFrame <= startFrame)
                return 0;
            Citizen citizenData = m_Common.GetCitizenData(citizen);
            uint day = m_Common.GetDay(startFrame, citizen);

            float percent = Unity.Mathematics.Random.CreateFromIndex(
                (uint)citizenData.m_PseudoRandom + 30000u + day
            ).NextFloat(m_ShoppingIntervalMin / 100f, m_ShoppingIntervalMax / 100f);

            uint duration = lastPossibleFrame - startFrame;
            uint endFrame = startFrame + (uint)(duration * percent);

            return endFrame;
        }

        public uint ShoppingEndFrame(Entity citizen, uint lastPossibleFrame) {
            Citizen citizenData = m_Common.GetCitizenData(citizen);
            uint startFrame = GetShoppingStartFrame(citizen);
            return ShoppingEndFrame(citizen, lastPossibleFrame, startFrame);
        }

        public uint GetLasePossibleFrame(Entity citizen) {
            return m_Common.GetLastPossibleFrame(citizen);
        }

        public bool IsEndOfShopping(Entity citizen) {
            if (!m_Common.IsSmallCityBehaviour(citizen) || !m_NormalShopping)
                return true;

            if (!m_ShoppingStarts.HasComponent(citizen))
                return true;

            Citizen citizenData = m_Common.GetCitizenData(citizen);
            uint endFrame = GetShoppingEndFrame(citizen);

            if (endFrame == 0)
                return true;

            return m_Common.GetSimulationFrame() >= endFrame;
        }

        public bool BuyVirtualGoodsPhysically(Entity citizen) {
            return m_NormalShopping && m_PhysicalVirtualShopping &&
                   m_Common.IsSmallCityBehaviour(citizen);
        }

        public void PurchaseAtShop(Entity citizen, Entity building, TravelPurpose purpose) {
            if (!IsSmallCityBehaviour(citizen) || !m_NormalShopping)
                return;

            if (!m_ShoppingStarts.TryGetComponent(citizen, out CmpShoppingStart shopping))
                return;

            if (shopping.m_PurchaseMade)
                return;

            if (!m_Building.Get().TryGetSeller(building, purpose.m_Resource, out Entity seller))
                return;

            int available = m_Resource.Get().GetResourceAmount(seller, purpose.m_Resource);
            int amount = math.min(purpose.m_Data, available);

            if (amount <= 0)
                return;

            if (!m_Household.Get().TryGetHousehold(citizen, out Entity household))
                return;

            m_Common.AddCmp(citizen, new ResourceBought {
                m_Payer = household,
                m_Seller = seller,
                m_Resource = purpose.m_Resource,
                m_Amount = amount,
                m_Distance = 0f
            });
            
            shopping.m_PurchaseMade = true;
            m_Common.SetCmp(citizen, shopping);

        }        

        public void PrintShoppingIssue(Entity citizen, bool isVirtualResource, bool isTripSuppressed, bool hasAffordableAmount) {
            bool physicalVirtual = isVirtualResource && BuyVirtualGoodsPhysically(citizen);

            if (!hasAffordableAmount)
                PrintShoppingFailure(citizen, CustomEventType.ShopNoMoney);
            else if ((isVirtualResource || isTripSuppressed) && !physicalVirtual)
                m_Common.Send(citizen, CustomEventType.ShopOnline);
        }



        public void PrintShopDestinationUnavailable(Entity citizen) {
            PrintShoppingFailure(citizen, CustomEventType.ShopDestinationUnavailable);
        }

        public Entity PrintResourceBought(Entity household, Entity seller, Resource resource, int amount, int moneySpent) {
            if (!m_Household.Get().TryGetHouseholdCitizens(household, out var citizens))
                return Entity.Null;

            for (int i = 0; i < citizens.Length; i++) {
                Entity citizen = citizens[i].m_Citizen;

                bool matched = false;

                if (m_Resource.Get().TryGetResourceBought(citizen, out ResourceBought bought)) {
                    matched = bought.m_Payer == household &&
                              bought.m_Seller == seller &&
                              bought.m_Resource == resource &&
                              bought.m_Amount == amount;
                }

                if (!matched) {
                    matched = m_Resource.Get().IsMatchingResourceBuyer(
                        citizen, household, seller, resource, amount
                    );
                }

                if (!matched)
                    continue;

                m_Common.AddParameter(amount);
                m_Common.AddParameter(EconomyUtils.GetNameFixed(resource));
                m_Common.AddParameter(moneySpent);
                m_Common.Send(citizen, CustomEventType.ResourceBought);
                return citizen;
            }

            return Entity.Null;
        }

        public void PrintShoppingDebug(Entity citizen, FixedString512Bytes message) {
            m_Common.AddParameter(message);
            m_Common.Send(citizen, CustomEventType.DebugMessage);
        }

        private void PrintShoppingFailure(Entity citizen, CustomEventType eventType) {
            m_Common.SetWatchHint(EventHint.CounterWatchEvent);
            m_Common.SetHint(EventHint.CanRepeat);
            m_Common.Send(citizen, eventType);
        }

        public void Update(ref SystemState state) {
            m_Common.Update(ref state);
            m_ShoppingStarts.Update(ref state);
            m_ShoppingAttempts.Update(ref state);
            m_ShopFound.Update(ref state);
            m_ShopResourceFound.Update(ref state);

            m_Building.Update(ref state);
            m_Travel.Update(ref state);
            m_Resource.Update(ref state);
            m_Household.Update(ref state);
        }


       
    }
}
