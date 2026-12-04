import { Component, type ErrorInfo, type ReactNode } from 'react';
import { logError } from '../../bridge/bridge';
import { Button } from './Button';
import { EmptyState } from './EmptyState';

type State = { error: Error | null };

/** Błąd renderowania ekranu: komunikat zamiast pustej strony, wpis w logu aplikacji, „Spróbuj ponownie”. */
export class ErrorBoundary extends Component<{ children: ReactNode }, State> {
  state: State = { error: null };

  static getDerivedStateFromError(error: Error): State {
    return { error };
  }

  componentDidCatch(error: Error, info: ErrorInfo): void {
    logError(`Błąd ekranu${info.componentStack ? ` (${info.componentStack.trim().split('\n')[0]})` : ''}`, error);
  }

  render() {
    if (!this.state.error) return this.props.children;
    return (
      <EmptyState
        icon="alert"
        title="Ten widok napotkał błąd"
        description={`${this.state.error.message}. Szczegóły zapisano w logu aplikacji.`}
        action={<Button onClick={() => this.setState({ error: null })}>Spróbuj ponownie</Button>}
      />
    );
  }
}
