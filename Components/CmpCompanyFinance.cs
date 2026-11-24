using Colossal.Serialization.Entities;
using Unity.Entities;
using UnityEngine.PlayerLoop;

namespace BitulaMod.Components {
    public struct CmpCompanyFinance : IComponentData, ISerializable {
        public uint m_Day;
        public long m_ShoppingIncome;
        public long m_LeisureIncome;
        public long m_Wages;
        public long m_Rent;
        public long m_Expenses;
        public long m_Electricity;
        public long m_Garbage;

        public void Serialize<TWriter>(TWriter writer) where TWriter : IWriter {
            writer.Write(m_Day);
            writer.Write(m_ShoppingIncome);
            writer.Write(m_LeisureIncome);
            writer.Write(m_Wages);
            writer.Write(m_Expenses);
            writer.Write(m_Rent);
            writer.Write(m_Electricity);
            writer.Write(m_Garbage);
        }

        public void Deserialize<TReader>(TReader reader) where TReader : IReader {
            reader.Read(out m_Day);
            reader.Read(out m_ShoppingIncome);
            reader.Read(out m_LeisureIncome);
            reader.Read(out m_Wages);
            reader.Read(out m_Expenses);
            reader.Read(out m_Rent);
            reader.Read(out m_Electricity);
            reader.Read(out m_Garbage);
        }
    }
}