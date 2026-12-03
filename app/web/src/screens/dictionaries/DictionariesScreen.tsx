import { useEffect, useRef, useState } from 'react';
import { bridge } from '../../bridge/bridge';
import { useBridgeEvent } from '../../bridge/hooks';
import { Button, PageHeader, useNotify } from '../../ui/components';
import { DictionaryWorkspace, type OpenRequest } from './DictionaryWorkspace';

/**
 * Ekran Słowniki (moduł MasterData, trasa /dictionaries): słowniki globalne z edycją jak arkusz, historią wierszy, wymianą przez Excel;
 * „Dodaj z HR” (Osoby), „Uzupełnij z ACTUALS” (Cost Category), „Formuły narzutów” i „Struktura P1S” – okna WPF.
 * „Popraw w aplikacji” (wynik kontroli przebiegu) otwiera słownik z filtrem: Dictionaries.TakeOpen przy wejściu, zdarzenie Dictionaries.Open.
 */
export function DictionariesScreen() {
  const { notify, notifyError } = useNotify();
  const [open, setOpen] = useState<OpenRequest | null>(null);
  const seq = useRef(0);
  const [p1sBusy, setP1sBusy] = useState(false);

  const take = () =>
    bridge()
      .call('Dictionaries.TakeOpen')
      .then((request) => request && setOpen({ ...request, seq: ++seq.current }))
      .catch(() => undefined);
  useEffect(() => void take(), []);
  useBridgeEvent('Dictionaries.Open', () => void take());
  useBridgeEvent('Screen.Activated', () => void take());

  const openP1s = async () => {
    setP1sBusy(true);
    try {
      const result = await bridge().call('Dictionaries.OpenP1s');
      if (!result.done) notify({ tone: 'info', title: result.message });
    } catch (error) {
      notifyError('Nie udało się otworzyć struktury P1S', error);
    } finally {
      setP1sBusy(false);
    }
  };

  return (
    <div className="ui-page dictionaries">
      <PageHeader
        title="Słowniki"
        subtitle="Słowniki globalne – wspólne dla wszystkich programów; zmiany z historią i walidacją."
        actions={
          <Button icon="external" onClick={() => void openP1s()} busy={p1sBusy} title="Drzewo LOG.WBS z PZLPROD (tylko do odczytu) – osobne okno">
            Struktura P1S (PZLPROD)
          </Button>
        }
      />
      <DictionaryWorkspace project={null} groups={['global']} open={open} />
    </div>
  );
}
