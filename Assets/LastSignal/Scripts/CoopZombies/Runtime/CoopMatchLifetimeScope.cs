using System;
using MessagePipe;
using UnityEngine;
using VContainer;
using VContainer.Unity;

namespace LastSignal.CoopZombies.Runtime
{
    /// <summary>
    /// Opt-in VContainer scope that wires zero-GC MessagePipe pub/sub brokers using explicit
    /// closed-generic factory registrations (IL2CPP-safe, zero open-generic reflection).
    /// </summary>
    public sealed class CoopMatchLifetimeScope : LifetimeScope
    {
        [SerializeField] private CoopArenaMapCatalog _arenaMapCatalog;
        [SerializeField] private bool _bindGlobalMessagePipe;

        public CoopArenaMapCatalog ArenaMapCatalog => _arenaMapCatalog;

        public void SetArenaMapCatalog(CoopArenaMapCatalog catalog)
        {
            _arenaMapCatalog = catalog;
        }

        protected override void Configure(IContainerBuilder builder)
        {
            var options = new MessagePipeOptions
            {
                InstanceLifetime = InstanceLifetime.Scoped,
                EnableCaptureStackTrace = false,
                HandlingSubscribeDisposedPolicy = HandlingSubscribeDisposedPolicy.Ignore
            };

            builder.RegisterInstance(options);
            builder.Register(
                resolver => new MessagePipeDiagnosticsInfo(resolver.Resolve<MessagePipeOptions>()),
                Lifetime.Singleton);
            builder.Register(
                _ => new AttributeFilterProvider<MessageHandlerFilterAttribute>(),
                Lifetime.Singleton);
            builder.Register(
                _ => new AttributeFilterProvider<AsyncMessageHandlerFilterAttribute>(),
                Lifetime.Singleton);
            builder.Register<IServiceProvider>(
                resolver => new VContainerServiceProviderAdapter(resolver),
                Lifetime.Singleton);
            builder.Register(
                resolver => new FilterAttachedMessageHandlerFactory(
                    resolver.Resolve<MessagePipeOptions>(),
                    resolver.Resolve<AttributeFilterProvider<MessageHandlerFilterAttribute>>(),
                    resolver.Resolve<IServiceProvider>()),
                Lifetime.Singleton);
            builder.Register(
                resolver => new FilterAttachedAsyncMessageHandlerFactory(
                    resolver.Resolve<MessagePipeOptions>(),
                    resolver.Resolve<AttributeFilterProvider<AsyncMessageHandlerFilterAttribute>>(),
                    resolver.Resolve<IServiceProvider>()),
                Lifetime.Singleton);
            builder.Register(
                resolver => new EventFactory(
                    resolver.Resolve<MessagePipeOptions>(),
                    resolver.Resolve<MessagePipeDiagnosticsInfo>(),
                    resolver.Resolve<FilterAttachedMessageHandlerFactory>(),
                    resolver.Resolve<FilterAttachedAsyncMessageHandlerFactory>()),
                Lifetime.Singleton);

            RegisterMessageBroker<ZombieKilledEvent>(builder);
            RegisterMessageBroker<WaveChangedEvent>(builder);
            RegisterMessageBroker<PerkAcquiredEvent>(builder);
            RegisterMessageBroker<FlashlightFaultEvent>(builder);

            if (_arenaMapCatalog != null)
                builder.RegisterInstance(_arenaMapCatalog);

            if (_bindGlobalMessagePipe)
            {
                builder.RegisterBuildCallback(
                    resolver => GlobalMessagePipe.SetProvider(resolver.Resolve<IServiceProvider>()));
            }
        }

        public static void RegisterMessageBroker<TMessage>(IContainerBuilder builder)
        {
            builder.Register(
                resolver => new MessageBrokerCore<TMessage>(
                    resolver.Resolve<MessagePipeDiagnosticsInfo>(),
                    resolver.Resolve<MessagePipeOptions>()),
                Lifetime.Singleton);

            builder.Register(
                resolver => new MessageBroker<TMessage>(
                    resolver.Resolve<MessageBrokerCore<TMessage>>(),
                    resolver.Resolve<FilterAttachedMessageHandlerFactory>()),
                Lifetime.Singleton)
                .As<IPublisher<TMessage>, ISubscriber<TMessage>>();
        }

        private sealed class VContainerServiceProviderAdapter : IServiceProvider
        {
            private readonly IObjectResolver _resolver;

            public VContainerServiceProviderAdapter(IObjectResolver resolver)
            {
                _resolver = resolver;
            }

            public object GetService(Type serviceType)
            {
                return _resolver.TryResolve(serviceType, out object resolved) ? resolved : null;
            }
        }
    }
}
