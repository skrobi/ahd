import { useEffect, useRef, useState } from 'react';
import { bridge } from '../../bridge/bridge';
import { useBridgeEvent } from '../../bridge/hooks';
import { navigate } from '../../router/router';
import { Button, PageHeader } from '../../ui/components';
import { DictionaryWorkspace, type OpenRequest } from './DictionaryWorkspace';

/**
 * Ekran Słowniki (moduł MasterData, trasa /dictionaries): słowniki globalne z edycją jak arkusz, historią wierszy, wymianą przez Excel;
 * „Dodaj z HR” (Osoby), „Uzupełnij z ACTUALS” (Cost Category), „Formuły narzutów” (/dictionaries/formulas), „Struktura P1S”
 * (/dictionaries/p1s).
 * „Popraw w aplikacji” (wynik kontroli przebiegu) otwiera słownik z filtrem: Dictionaries.TakeOpen przy wejściu, zdarzenie Dictionaries.Open.
 */
export function DictionariesScreen() {
  const [open, setOpen] = useState<OpenRequest | null>(null);
  const seq = useRef(0);

  const take = () =>
    bridge()
      .call('Dictionaries.TakeOpen')
      .then((request) => request && setOpen({ ...request, seq: ++seq.current }))
      .catch(() => undefined);
  useEffect(() => void take(), []);
  useBridgeEvent('Dictionaries.Open', () => void take());
  useBridgeEvent('Screen.Activated', () => void take());

  return (
    <div className="ui-page dictionaries">
      <PageHeader
        title="Słowniki"
        subtitle="Słowniki globalne – wspólne dla wszystkich programów; zmiany z historią i walidacją."
        actions={
          <Button icon="layers" onClick={() => navigate('/dictionaries/p1s')} title="Drzewo LOG.WBS z PZLPROD (tylko do odczytu)">
            Struktura P1S (PZLPROD)
          </Button>
        }
      />
      <DictionaryWorkspace project={null} groups={['global']} open={open} />
    </div>
  );
}
