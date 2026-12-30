import { useId, useState } from 'react';
import type { ClipboardEvent } from 'react';
import { parsePlateNumber } from './plate';

export function PlateNumberInput({ value, onChange }: { value: string; onChange: (value: string) => void }) {
  const id = useId();
  const [error, setError] = useState('');
  const plate = parsePlateNumber(value);
  const [prefix, serial = ''] = plate ? [plate.prefix, plate.serial] : value.split(' - ');

  function update(part: 'prefix' | 'serial', text: string) {
    const next = text.toUpperCase();
    const valid = part === 'prefix' ? /^(?:\d{0,2}|\d{2}[A-Z])$/.test(next) : /^\d{0,5}$/.test(next);
    if (!valid) {
      setError(part === 'prefix' ? 'Nhập 2 số và 1 chữ cái, ví dụ 30K.' : 'Dãy số gồm đúng 5 chữ số.');
      return;
    }
    setError('');
    onChange(part === 'prefix' ? `${next} - ${serial}` : `${prefix} - ${next}`);
  }

  function paste(event: ClipboardEvent<HTMLInputElement>, part: 'prefix' | 'serial') {
    const text = event.clipboardData.getData('text').trim();
    const fullPlate = parsePlateNumber(text);
    event.preventDefault();
    if (fullPlate) {
      setError('');
      onChange(`${fullPlate.prefix} - ${fullPlate.serial}`);
      return;
    }
    const input = event.currentTarget;
    const current = part === 'prefix' ? prefix : serial;
    update(part, current.slice(0, input.selectionStart ?? 0) + text + current.slice(input.selectionEnd ?? current.length));
  }

  return <fieldset className="field plate-number-field">
    <legend>Biển số</legend>
    <div className="plate-number-input">
      <input aria-label="Mã tỉnh và sê-ri biển số" aria-describedby={`${id}-hint`} required pattern="[0-9]{2}[A-Z]" title="2 chữ số và 1 chữ cái in hoa, ví dụ 30K" placeholder="30K" autoComplete="off" autoCapitalize="characters" spellCheck={false} value={prefix} onChange={(event) => update('prefix', event.target.value)} onPaste={(event) => paste(event, 'prefix')} />
      <span aria-hidden="true"> - </span>
      <input aria-label="Dãy 5 chữ số của biển số" aria-describedby={`${id}-hint`} required pattern="[0-9]{5}" title="Đúng 5 chữ số, ví dụ 12345" placeholder="12345" inputMode="numeric" autoComplete="off" value={serial} onChange={(event) => update('serial', event.target.value)} onPaste={(event) => paste(event, 'serial')} />
    </div>
    <small id={`${id}-hint`} className={error ? 'field-message error' : 'field-message'} aria-live="polite">{error || 'Định dạng: 30K - 12345'}</small>
  </fieldset>;
}
