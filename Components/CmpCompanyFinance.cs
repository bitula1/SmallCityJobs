using Colossal.Serialization.Entities;
using Unity.Entities;
using BitulaMod.Config;

namespace BitulaMod.Components {
    public struct CmpCompanyFinance : IComponentData, ISerializable {
        public uint m_Day;
        private unsafe fixed long m_Values[(int)FinanceType.Count];

        public unsafe long this[FinanceType type] {
            get => m_Values[(int)type];
            set => m_Values[(int)type] = value;
        }

        public unsafe void ResetValues() {
            for (int i = 0; i < (int)FinanceType.Count; i++)
                m_Values[i] = 0L;
        }

        public void Serialize<TWriter>(TWriter writer) where TWriter : IWriter {
            writer.Write(m_Day);
            writer.Write((int)FinanceType.Count);

            for (int i = 0; i < (int)FinanceType.Count; i++)
                writer.Write(this[(FinanceType)i]);
        }

        public void Deserialize<TReader>(TReader reader) where TReader : IReader {
            reader.Read(out m_Day);
            reader.Read(out int count);

            ResetValues();

            for (int i = 0; i < count; i++) {
                reader.Read(out long value);

                if (i < (int)FinanceType.Count)
                    this[(FinanceType)i] = value;
            }
        }
    }
}