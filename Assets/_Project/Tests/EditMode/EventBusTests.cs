using Game.Core;
using NUnit.Framework;

namespace Game.Damage.Tests
{
    public class EventBusTests
    {
        struct Ping { public int Value; }

        [SetUp, TearDown]
        public void Clear() => EventBus<Ping>.Clear();

        [Test]
        public void Raise_DeliversToAllSubscribers()
        {
            int sum = 0;
            GameEventHandler<Ping> a = (in Ping p) => sum += p.Value;
            GameEventHandler<Ping> b = (in Ping p) => sum += p.Value * 10;
            EventBus<Ping>.Subscribe(a);
            EventBus<Ping>.Subscribe(b);
            EventBus<Ping>.Subscribe(a); // duplicate ignored

            EventBus<Ping>.Raise(new Ping { Value = 2 });

            Assert.AreEqual(22, sum);
            Assert.AreEqual(2, EventBus<Ping>.SubscriberCount);
        }

        [Test]
        public void UnsubscribeDuringRaise_DoesNotSkipOtherHandlers()
        {
            int calls = 0;
            GameEventHandler<Ping> second = (in Ping p) => calls++;
            GameEventHandler<Ping> first = null;
            first = (in Ping p) => { calls++; EventBus<Ping>.Unsubscribe(first); };
            EventBus<Ping>.Subscribe(first);
            EventBus<Ping>.Subscribe(second);

            EventBus<Ping>.Raise(default);
            EventBus<Ping>.Raise(default);

            Assert.AreEqual(3, calls);
            Assert.AreEqual(1, EventBus<Ping>.SubscriberCount);
        }
    }
}
