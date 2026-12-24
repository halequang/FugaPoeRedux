using Avalonia;
using Avalonia.Data;
using PoeRedux.Services;

namespace PoeRedux.Views;

/// <summary>
/// A text of the app in XAML, <c>{l:T 'Restore original'}</c>, that follows the language. As with <see cref="Phrase.T(string)"/>,
/// a test finds each one and fails when it has no translation.
/// </summary>
public sealed class TExtension
{
    public TExtension() { }
    public TExtension(string text) => Text = text;

    public string Text { get; set; } = "";

    public BindingBase ProvideValue() => new Follower(Phrase.Known(Text)).ToBinding();

    // Rows of lists come and go, and the event is static: it knows a subscription only weakly, so that it keeps no control alive.
    private sealed class Follower(Phrase phrase) : IObservable<string>
    {
        public IDisposable Subscribe(IObserver<string> observer)
        {
            observer.OnNext(phrase);
            return new Subscription(phrase, observer);
        }
    }

    private sealed class Subscription : IDisposable
    {
        private readonly Phrase _phrase;
        private readonly Action _listen;
        private IObserver<string>? _observer;

        public Subscription(Phrase phrase, IObserver<string> observer)
        {
            (_phrase, _observer) = (phrase, observer);
            _listen = Listener(new WeakReference<Subscription>(this));
            Phrase.LanguageChanged += _listen;
        }

        // Static, so that the listener holds nothing but the weak reference, and leaves once that is empty.
        private static Action Listener(WeakReference<Subscription> weak)
        {
            Action? listen = null;
            listen = () =>
            {
                if (weak.TryGetTarget(out var subscription))
                    subscription._observer?.OnNext(subscription._phrase);
                else
                    Phrase.LanguageChanged -= listen;
            };
            return listen;
        }

        public void Dispose()
        {
            _observer = null;
            Phrase.LanguageChanged -= _listen;
        }
    }
}
