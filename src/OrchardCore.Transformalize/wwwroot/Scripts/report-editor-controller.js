// Table editing shares the report's GET contract and scoped lifecycle.
(function () {
   // Field IDs use letters, digits, underscores, and hyphen-prefixed hex escapes.
   function escapeField(field) {
      return field.replace(/[^A-Za-z0-9_]/g, character => '-' + character.charCodeAt(0).toString(16).padStart(4, '0'));
   }

   function unescapeField(field) {
      return field.replace(/-([0-9a-f]{4})/g, (_, code) => String.fromCharCode(parseInt(code, 16)));
   }

   class ReportEditorController extends Stimulus.Controller {
      static targets = ['state'];

      connect() { this.lastChecked = null; this.dragged = null; }

      get boxes() { return [...this.element.querySelectorAll('.field-check')]; }

      readState() {
         const edits = Object.fromEntries(['h', 's', 'f1', 'f2', 'ta', 'e', 'r', 'o'].map(name => [name, []]));
         for (const group of this.stateTarget.value.split('~')) {
            const [name, ...fields] = group.split('.');
            if (Object.hasOwn(edits, name)) {
               edits[name] = fields.map(unescapeField);
            }
         }
         return edits;
      }

      writeState(edits) {
         const groups = Object.entries(edits).filter(([, fields]) => fields.length)
            .map(([name, fields]) => [name, ...fields.map(escapeField)].join('.'));
         this.stateTarget.value = groups.join('~') || '1';
      }

      toggle(event) {
         const boxes = this.boxes, input = event.currentTarget;
         if (event.shiftKey && boxes.includes(this.lastChecked)) {
            const start = boxes.indexOf(input), end = boxes.indexOf(this.lastChecked);
            boxes.slice(Math.min(start, end), Math.max(start, end) + 1)
               .forEach(box => { box.checked = this.lastChecked.checked; });
         }
         this.lastChecked = input;
      }

      apply(event) {
         const fields = this.boxes.filter(box => box.checked).map(box => box.dataset.src);
         if (!fields.length) return;
         const state = this.readState();
         const add = name => { state[name] = [...new Set([...state[name], ...fields])]; };
         const remove = (name, values) => { state[name] = state[name].filter(value => !values.includes(value)); };
         const clearEdits = values => Object.keys(state).filter(name => name !== 'h').forEach(name => remove(name, values));
         const command = event.params.command;
         switch (command) {
            case 'hide':
               add('h');
               clearEdits(state.h);
               // Keep hidden columns in the DOM so subsequent local reordering stays aligned.
               this.element.querySelectorAll('table').forEach(table => {
                  [...table.tHead.rows[0].cells].forEach((header, index) => {
                     if (state.h.includes(header.dataset.src)) {
                        [...table.rows].forEach(row => { if (row.cells[index]) row.cells[index].hidden = true; });
                     }
                  });
               });
               this.boxes.forEach(box => { if (state.h.includes(box.dataset.src)) box.checked = false; });
               break;
            case 'search': add('s'); remove('f1', state.s); remove('f2', state.s); break;
            case 'facet': add('f1'); remove('s', state.f1); remove('f2', state.f1); break;
            case 'facets': add('f2'); remove('s', state.f2); remove('f1', state.f2); break;
            case 'timeago': add('ta'); break;
            case 'ellipsis': add('e'); break;
            case 'raw': add('r'); break;
            case 'clear': clearEdits(fields); break;
            default: return;
         }
         this.writeState(state);
         if (command !== 'hide') this.dispatch('search');
      }

      dragStart(event) {
         this.dragged = event.currentTarget;
         event.dataTransfer.effectAllowed = 'move';
         event.dataTransfer.setData('text/plain', this.dragged.dataset.src);
      }

      dragOver(event) {
         if (this.dragged && this.dragged.parentElement === event.currentTarget.parentElement) {
            event.preventDefault();
            event.dataTransfer.dropEffect = 'move';
         }
      }

      drop(event) {
         event.preventDefault();
         if (this.dragged) this.move(this.dragged, event.currentTarget);
         this.dragged = null;
      }

      dragEnd() { this.dragged = null; }

      moveKey(event) {
         if (!event.altKey || !['ArrowLeft', 'ArrowRight'].includes(event.key)) return;
         event.preventDefault();
         const header = event.currentTarget;
         const headers = [...header.parentElement.cells].filter(cell => cell.draggable && !cell.hidden);
         const target = headers[headers.indexOf(header) + (event.key === 'ArrowLeft' ? -1 : 1)];
         if (target) this.move(header, target);
      }

      move(header, target) {
         if (header === target || header.parentElement !== target.parentElement) return;
         const table = header.closest('table');
         const from = header.cellIndex, to = target.cellIndex;
         [...table.rows].forEach(row => {
            const cell = row.cells[from], destination = row.cells[to];
            if (cell && destination) row.insertBefore(cell, from < to ? destination.nextSibling : destination);
         });
         const state = this.readState();
         state.o = [...table.tHead.rows[0].cells].filter(cell => cell.dataset.src && !cell.hidden).map(cell => cell.dataset.src);
         this.writeState(state);
         header.focus();
      }
   }
   window.TransformalizeReportControllers['report-editor'] = ReportEditorController;
})();
