const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const vm = require('node:vm');
const test = require('node:test');
const ts = require('typescript');

function loadSource(filename, dependencies = {}) {
  const module = { exports: {} };
  const source = fs.readFileSync(path.join(__dirname, '../src', filename), 'utf8');
  const { outputText } = ts.transpileModule(source, {
    compilerOptions: { module: ts.ModuleKind.CommonJS, jsx: ts.JsxEmit.ReactJSX }
  });
  vm.runInNewContext(outputText, {
    module, exports: module.exports,
    require: (name) => dependencies[name] || require(name)
  });
  return module.exports;
}

const plate = loadSource('plate.ts');

test('formats compact, lowercase, legacy dotted and canonical plates consistently', () => {
  for (const value of ['30K12345', '30k-123.45', ' 30K - 12345 ', '30K 12345']) {
    assert.equal(plate.formatPlateNumber(value), '30K - 12345');
  }
  assert.equal(plate.formatPlateNumber('01a-001.23'), '01A - 00123');
});

test('rejects incomplete or excess characters without truncating an identity', () => {
  for (const value of ['', '3K12345', '300K12345', '30KK12345', '30K1234', '30K123456', '30K12X45', '30K--12345']) {
    assert.equal(plate.parsePlateNumber(value), null, value);
  }
  assert.equal(plate.formatPlateNumber('30K123456'), '30K123456');
});

test('search matches equivalent formats and retains province and description search', () => {
  for (const value of ['30k12345', '30K - 12345', '30K-123.45', '12345', ' 30K ']) {
    assert.equal(plate.matchesAuctionSearch('30K-123.45', '30', 'Demo auction', value), true, value);
  }
  assert.equal(plate.matchesAuctionSearch('30K - 12345', '30', 'Demo auction', '30k-123.45'), true);
  assert.equal(plate.matchesAuctionSearch('30K-123.45', '30', 'Demo auction', 'demo'), true);
  assert.equal(plate.matchesAuctionSearch('30K-123.45', '30', 'Demo auction', '51L'), false);
});

function input(value) {
  let changed;
  const { PlateNumberInput } = loadSource('PlateNumberInput.tsx', {
    './plate': plate,
    react: { useId: () => 'plate', useState: () => ['', () => {}] }
  });
  const tree = PlateNumberInput({ value, onChange: (next) => { changed = next; } });
  const controls = tree.props.children[1].props.children;
  return { prefix: controls[0].props, separator: controls[1], serial: controls[2].props, changed: () => changed };
}

test('form uses a fixed separator and required patterns for both segments', () => {
  const field = input('30K-123.45');
  assert.equal(field.prefix.value, '30K');
  assert.equal(field.serial.value, '12345');
  assert.equal(field.separator.props.children, ' - ');
  assert.equal(field.prefix.pattern, '[0-9]{2}[A-Z]');
  assert.equal(field.serial.pattern, '[0-9]{5}');
  assert.ok(field.prefix.required && field.serial.required);
});

test('typing preserves leading zeros, uppercases series and allows deletion', () => {
  const field = input('30K - 12345');
  field.prefix.onChange({ target: { value: '30a' } });
  assert.equal(field.changed(), '30A - 12345');
  field.serial.onChange({ target: { value: '00123' } });
  assert.equal(field.changed(), '30K - 00123');
  field.serial.onChange({ target: { value: '' } });
  assert.equal(field.changed(), '30K - ');
});

test('typing rejects excess or invalid characters instead of silently truncating', () => {
  for (const [part, value] of [['prefix', '30KK'], ['prefix', 'A30'], ['serial', '123456'], ['serial', '12A45']]) {
    const field = input('30K - 12345');
    field[part].onChange({ target: { value } });
    assert.equal(field.changed(), undefined);
  }
});

test('pasting an entire legacy plate into either segment normalizes both segments', () => {
  for (const part of ['prefix', 'serial']) {
    const field = input('30K - 12345');
    let prevented = false;
    field[part].onPaste({ clipboardData: { getData: () => '51l-001.23' }, preventDefault: () => { prevented = true; } });
    assert.equal(field.changed(), '51L - 00123');
    assert.ok(prevented);
  }
});
