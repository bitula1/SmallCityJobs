using BitulaMod.Components;
using BitulaMod.Config;
using Colossal.Mathematics;
using Game.Economy;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace BitulaMod.SmallCity {
    public struct SCCompanyFinance : ISCFeature<SCCompanyFinance> {
        private SCCommon m_Common;
        private ComponentLookup<CmpCompanyFinance> m_CompanyFinances;
        private bool m_RealFinance;

        public SCCommon Common {
            get => m_Common;
            set => m_Common = value;
        }

        public SCCompanyFinance Create(ref SystemState state, in SCCommon common) {
            return new SCCompanyFinance {
                m_Common = common,
                m_CompanyFinances = state.GetComponentLookup<CmpCompanyFinance>(false),
                m_RealFinance = Mod.Settings.RealFinance,
            };
        }

        public SCCompanyFinance Create() {
            return new SCCompanyFinance();
        }

        public bool TryGetCompanyFinance(Entity company, out CmpCompanyFinance finance) {
            finance = default;
            return m_RealFinance && m_CompanyFinances.TryGetComponent(company, out finance);
        }

        public long GetIncome(Entity company) {
            if (!m_RealFinance || !m_CompanyFinances.TryGetComponent(company, out CmpCompanyFinance finance))
                return 0;

            if (finance.m_Day != m_Common.GetCalendarDay())
                return 0;

            return finance[FinanceType.ShoppingIncome] + finance[FinanceType.LeisureIncome] + finance[FinanceType.DeliveryIncome];
        }


        public long GetExpenses(Entity company) {
            if (!m_RealFinance || !m_CompanyFinances.TryGetComponent(company, out CmpCompanyFinance finance))
                return 0;

            return finance.m_Day == m_Common.GetCalendarDay() ? finance[FinanceType.Expenses] : 0;
        }

        public void AddExpense(Entity company, int amount) {
            if (!m_RealFinance || amount <= 0 || !m_CompanyFinances.TryGetComponent(company, out CmpCompanyFinance finance))
                return;

            RollDay(ref finance, m_Common.GetCalendarDay());

            finance[FinanceType.Expenses] += amount;
            m_CompanyFinances[company] = finance;
        }
        public void AddMoney(Entity company, int amount, FinanceType type, DynamicBuffer<Resources> resources) {
            bool isIncome = type == FinanceType.ShoppingIncome ||
                            type == FinanceType.LeisureIncome ||
                            type == FinanceType.DeliveryIncome;

            EconomyUtils.AddResources(Resource.Money, isIncome ? amount : -amount, resources);

            if (m_RealFinance)
                AddMoney(company, amount, type);
        }


        private void AddMoney(Entity company, int amount, FinanceType type = FinanceType.Expenses) {
            if (amount == 0 || !m_CompanyFinances.TryGetComponent(company, out CmpCompanyFinance finance))
                return;

            RollDay(ref finance, m_Common.GetCalendarDay());

            finance[type] += amount;

            switch (type) {
                case FinanceType.ShoppingIncome:
                case FinanceType.LeisureIncome:
                case FinanceType.DeliveryIncome:
                case FinanceType.Expenses:
                    break;

                default:
                    finance[FinanceType.Expenses] += amount;
                    break;
            }

            m_CompanyFinances[company] = finance;
        }

        public void AddMoney(Entity company, int amount, float3 consumption, float3 fees, ref Unity.Mathematics.Random random, DynamicBuffer<Resources> resources) {
            EconomyUtils.AddResources(Resource.Money, -amount, resources);

            if (!m_RealFinance || amount <= 0 || !m_CompanyFinances.TryGetComponent(company, out CmpCompanyFinance finance))
                return;

            float3 costs = consumption * fees;
            float totalCost = math.csum(costs);

            if (totalCost <= 0f)
                return;

            int electricityPaid = math.clamp(MathUtils.RoundToIntRandom(ref random, amount * costs.x / totalCost), 0, amount);

            int remaining = amount - electricityPaid;
            float waterSewageCost = costs.y + costs.z;

            int waterPaid = waterSewageCost > 0f
                ? math.clamp(MathUtils.RoundToIntRandom(ref random, remaining * costs.y / waterSewageCost), 0, remaining)
                : 0;

            int sewagePaid = remaining - waterPaid;

            RollDay(ref finance, m_Common.GetCalendarDay());

            finance[FinanceType.Electricity] += electricityPaid;
            finance[FinanceType.Water] += waterPaid;
            finance[FinanceType.Sewage] += sewagePaid;
            finance[FinanceType.Expenses] += amount;

            m_CompanyFinances[company] = finance;
        }




        private static bool RollDay(ref CmpCompanyFinance finance, uint day) {
            if (finance.m_Day == day)
                return false;

            finance.ResetValues();
            finance.m_Day = day;

            return true;
        }

        public void Update(ref SystemState state) {
            m_Common.Update(ref state);
            m_CompanyFinances.Update(ref state);
            m_RealFinance = Mod.Settings.RealFinance;
        }
    }
}