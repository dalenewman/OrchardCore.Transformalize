const test = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const vm = require('node:vm');
const path = require('node:path');

function editor(value = '1', selected = ['B']) {
   const context = { Stimulus: { Controller: class {} }, window: { TransformalizeReportControllers: {} } };
   vm.runInNewContext(fs.readFileSync(path.join(__dirname, '../../src/OrchardCore.Transformalize/wwwroot/Scripts/report-editor-controller.js'), 'utf8'), context);
   const result = new context.window.TransformalizeReportControllers['report-editor']();
   result.stateTarget = { value };
   const boxes = ['A', 'B', 'C'].map(src => ({ checked: selected.includes(src), dataset: { src } }));
   result.element = { querySelectorAll: selector => selector === '.field-check' ? boxes : [] };
   result.events = [];
   result.dispatch = event => result.events.push(event);
   result.connect();
   result.applyCommand = command => result.apply({ params: { command } });
   return { result, boxes, value: () => result.stateTarget.value };
}

test('editor actions preserve existing choices and make filter types mutually exclusive', () => {
   for (const [command, expected] of [
      ['search', 's.A.B~f1.C'],
      ['facet', 's.A~f1.B.C~f2.A'],
      ['facets', 'f1.C~f2.A.B']
   ]) {
      const { result, value } = editor('s.A.B~f1.B.C~f2.A.B');
      result.applyCommand(command);
      assert.equal(value(), expected);
      assert.deepEqual(result.events, ['search']);
   }
});

test('Clear removes filters, formatting, and column order for the selected field', () => {
   const { result, value } = editor('h.D~s.A.B~f1.C~f2.B~ta.A.B~e.C~r.A~o.C.B.A');
   result.applyCommand('timeago');
   assert.equal(value(), 'h.D~s.A.B~f1.C~f2.B~ta.A.B~e.C~r.A~o.C.B.A');
   result.applyCommand('ellipsis');
   result.applyCommand('raw');
   result.applyCommand('raw');
   assert.equal(value(), 'h.D~s.A.B~f1.C~f2.B~ta.A.B~e.C.B~r.A.B~o.C.B.A');
   result.applyCommand('clear');
   assert.equal(value(), 'h.D~s.A~f1.C~ta.A~e.C~r.A~o.C.A');
});

test('field IDs round-trip through compact URLs with separators, whitespace, and Unicode', () => {
   const { result, value, boxes } = editor();
   boxes[1].dataset.src = 'A.B_C-D~| é🚀';
   result.applyCommand('raw');
   result.applyCommand('raw');
   assert.equal(value(), 'r.A-002eB_C-002dD-007e-007c-0020-00e9-d83d-de80');
   result.applyCommand('clear');
   assert.equal(value(), '1');
});

test('field range selection resets when the editor reconnects', () => {
   const { result, boxes } = editor('1', ['A']);
   result.toggle({ currentTarget: boxes[0] });
   boxes[2].checked = true;
   result.toggle({ currentTarget: boxes[2], shiftKey: true });
   assert.deepEqual(boxes.map(box => box.checked), [true, true, true]);
   result.connect();
   boxes[1].checked = false;
   result.toggle({ currentTarget: boxes[2], shiftKey: true });
   assert.equal(boxes[1].checked, false);
});

function table() {
   const header = ['selection', 'A', 'B', 'C'].map(src => ({ dataset: src === 'selection' ? {} : { src }, draggable: src !== 'selection', focus() { this.focused = true; } }));
   const rows = [header, ['selection', 'sort-A', 'sort-B', 'sort-C'].map(value => ({ value })), ['record', 'data-A', 'data-B', 'data-C'].map(value => ({ value }))]
      .map(cells => ({ cells, insertBefore(cell, reference) {
         cells.splice(cells.indexOf(cell), 1);
         cells.splice(reference ? cells.indexOf(reference) : cells.length, 0, cell);
      } }));
   const result = { rows, tHead: { rows: [rows[0]] } };
   rows.forEach(row => row.cells.forEach(cell => {
      cell.parentElement = row;
      cell.closest = () => result;
      Object.defineProperty(cell, 'cellIndex', { get: () => row.cells.indexOf(cell) });
      Object.defineProperty(cell, 'nextSibling', { get: () => row.cells[row.cells.indexOf(cell) + 1] || null });
   }));
   return result;
}

test('column reordering keeps headers, sort/filter cells, and data rows aligned', () => {
   const { result, value } = editor('r.B');
   const grid = table();
   result.move(grid.rows[0].cells[1], grid.rows[0].cells[3]);
   assert.equal(value(), 'r.B~o.B.C.A');
   assert.deepEqual(grid.rows[1].cells.map(cell => cell.value), ['selection', 'sort-B', 'sort-C', 'sort-A']);
   assert.deepEqual(grid.rows[2].cells.map(cell => cell.value), ['record', 'data-B', 'data-C', 'data-A']);
   assert.equal(grid.rows[0].cells[3].focused, true);
   assert.deepEqual(result.events, [], 'reordering is local until the next report request');
});

test('keyboard moves exclude the selection column and write the same ordering as drag/drop', () => {
   const { result, value } = editor();
   const grid = table();
   let prevented = 0;
   result.moveKey({ currentTarget: grid.rows[0].cells[1], altKey: true, key: 'ArrowLeft', preventDefault() { prevented++; } });
   assert.equal(value(), '1');
   result.moveKey({ currentTarget: grid.rows[0].cells[1], altKey: true, key: 'ArrowRight', preventDefault() { prevented++; } });
   assert.equal(value(), 'o.B.A.C');
   const dragged = grid.rows[0].cells[2];
   result.dragStart({ currentTarget: dragged, dataTransfer: { setData() {} } });
   result.drop({ currentTarget: grid.rows[0].cells[3], preventDefault() { prevented++; } });
   assert.equal(value(), 'o.B.C.A');
   assert.equal(result.dragged, null);
   assert.equal(prevented, 3);
});

test('Hide clears all editor changes for hidden fields and keeps table cells aligned', () => {
   const { result, value, boxes } = editor('s.A.B~f1.B~f2.B.C~ta.A.B~e.B.C~r.A.B~o.A.B.C');
   const grid = table();
   result.element.querySelectorAll = selector => selector === '.field-check' ? boxes : [grid];
   result.applyCommand('hide');
   assert.equal(value(), 'h.B~s.A~f2.C~ta.A~e.C~r.A~o.A.C');
   assert.equal(boxes[1].checked, false);
   assert.ok(grid.rows.every(row => row.cells[2].hidden));
   result.move(grid.rows[0].cells[1], grid.rows[0].cells[3]);
   assert.equal(value(), 'h.B~s.A~f2.C~ta.A~e.C~r.A~o.C.A');
   assert.deepEqual(result.events, [], 'Hide stays local until the next request, like the old editor');
});
