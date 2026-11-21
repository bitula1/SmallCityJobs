using Colossal.Serialization.Entities;
using Unity.Entities;

namespace BitulaMod.Components {
    public struct CmpShoppingAttempts : IComponentData, ISerializable {
        private const int SerializationVersion = 2;

        public uint m_Day;
        public byte m_TryCount;
        public bool m_Active;

        public void Serialize<TWriter>(TWriter writer) where TWriter : IWriter {
            writer.Write(SerializationVersion);
            writer.Write(m_Day);
            writer.Write(m_TryCount);
            writer.Write(m_Active);
        }

        public void Deserialize<TReader>(TReader reader) where TReader : IReader {
            reader.Read(out int version);
            reader.Read(out m_Day);
            reader.Read(out m_TryCount);

            if (version >= 2) {
                reader.Read(out m_Active);
            } else {
                m_Active = false;
            }
        }
    }
}