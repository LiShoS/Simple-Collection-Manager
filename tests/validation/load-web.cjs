'use strict';
// Node checks execute the same scripts in the same order as the desktop.
const fs = require('node:fs');
const path = require('node:path');
const vm = require('node:vm');

module.exports = function loadWeb(sandbox) {
  const root = path.resolve(__dirname, '../../src/Scm.Desktop/Web');
  const html = fs.readFileSync(path.join(root, 'index.html'), 'utf8');
  const scripts = [...html.matchAll(/<script\s+src="([a-z-]+\.js)"\s+defer\s*>\s*<\/script>/g)];
  if (scripts.at(-1)?.[1] !== 'app.js') throw new Error('Missing app entry point');
  vm.createContext(sandbox);
  for (const [, filename] of scripts) {
    let source = fs.readFileSync(path.join(root, filename), 'utf8');
    if (filename === 'app.js') {
      const start = source.lastIndexOf('// SCM bootstrap');
      if (start < 0) throw new Error('Frontend bootstrap not found');
      source = source.slice(0, start);
    }
    vm.runInContext(source, sandbox, { filename });
  }
};
