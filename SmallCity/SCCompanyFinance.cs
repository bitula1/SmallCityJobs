using BitulaMod.Components;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace BitulaMod.SmallCity {
    public struct SCCompanyFinance : ISCFeature<SCCompanyFinance> {
        private SCCommon m_Common;
        private ComponentLookup<CmpCompanyFinance> m_CompanyFinances;

        public SCCommon Common {
            get => m_Common;
            set => m_Common = value;
        }

        public SCCompanyFinance Create(ref SystemState state, in SCCommon common) {
            return new SCCompanyFinance {
                m_Common = common,
                m_CompanyFinances = state.GetComponentLookup<CmpCompanyFinance>(false)
            };
        }

        public SCCompanyFinance Create() {
            return new SCCompanyFinance();
        }

        public bool TryGetCompanyFinance(Entity company, out CmpCompanyFinance finance) {
            return m_CompanyFinances.TryGetComponent(company, out finance);
        }

        public long GetIncome(Entity company) {
            if (!m_CompanyFinances.TryGetComponent(company, out CmpCompanyFinance finance))
                return 0;

            uint day = m_Common.GetDay();

            if (finance.m_Day == day)
                return finance.m_ShoppingIncome + finance.m_LeisureIncome;

            return 0;
        }

        public long GetExpenses(Entity company) {
            if (!m_CompanyFinances.TryGetComponent(company, out CmpCompanyFinance finance))
                return 0;
            uint day = m_Common.GetDay();
            return finance.m_Day == day ? finance.m_Expenses : 0;
        }

        public void AddExpense(Entity company, int amount) {
            if (amount <= 0 ||
                !m_CompanyFinances.TryGetComponent(company, out CmpCompanyFinance finance))
                return;
            uint day = m_Common.GetDay();
            RollDay(ref finance, day);
            finance.m_Expenses += amount;
            m_CompanyFinances[company] = finance;
        }

        public void AddWages(Entity company, int amount) {
            if (!m_CompanyFinances.TryGetComponent(company, out CmpCompanyFinance finance))  return;
            RollDay(ref finance, m_Common.GetDay());
            finance.m_Wages += amount;
            finance.m_Expenses += amount;
            m_CompanyFinances[company] = finance;
        }

        public void AddShoppingIncome(Entity company, int amount) {
            AddIncome(company, amount, true);
        }

        public void AddLeisureIncome(Entity company, int amount) {
            AddIncome(company, amount, false);
        }       

        private void AddIncome(Entity company, int amount, bool shopping) {
            if (amount <= 0 ||
                !m_CompanyFinances.TryGetComponent(company, out CmpCompanyFinance finance))
                return;

            uint day = m_Common.GetDay();

            RollDay(ref finance, day);

            if (shopping)
                finance.m_ShoppingIncome += amount;
            else
                finance.m_LeisureIncome += amount;

            m_CompanyFinances[company] = finance;
        }

        public void AddRent(Entity company, int amount) {
            if (!m_CompanyFinances.TryGetComponent(company, out CmpCompanyFinance finance))
                return;

            RollDay(ref finance, m_Common.GetDay());

            finance.m_Rent += amount;
            finance.m_Expenses += amount;

            m_CompanyFinances[company] = finance;
        }
        public void AddElectricity(Entity company, int amount, float3 consumption, float3 fees) {
            if (!m_CompanyFinances.TryGetComponent(company, out CmpCompanyFinance finance))
                return;

            float totalCost = math.csum(consumption * fees);
            float electricityCost = consumption.x * fees.x;
            int electricityPaid = totalCost != 0f
                ? (int)math.round(amount * electricityCost / totalCost)
                : 0;

            RollDay(ref finance, m_Common.GetDay());

            finance.m_Electricity += electricityPaid;
            finance.m_Expenses += electricityPaid;

            m_CompanyFinances[company] = finance;
        }

        public void AddGarbage(Entity company, int amount) {
            if (!m_CompanyFinances.TryGetComponent(company, out CmpCompanyFinance finance))
                return;

            RollDay(ref finance, m_Common.GetDay());

            finance.m_Garbage += amount;
            finance.m_Expenses += amount;

            m_CompanyFinances[company] = finance;
        }


        public static bool RollDay(ref CmpCompanyFinance finance, uint day) {
            if (finance.m_Day == day)
                return false;

            finance.m_ShoppingIncome = 0;
            finance.m_LeisureIncome = 0;
            finance.m_Wages = 0;
            finance.m_Expenses = 0;
            finance.m_Rent = 0;
            finance.m_Day = day;
            finance.m_Electricity = 0;
            finance.m_Garbage = 0;

            return true;
        }

        public void Update(ref SystemState state) {
            m_Common.Update(ref state);
            m_CompanyFinances.Update(ref state);
        }
    }
}