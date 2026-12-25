// @vitest-environment node
import { ESLint } from 'eslint';
import { beforeAll, describe, expect, it } from 'vitest';

const eslint = new ESLint();

async function boundaryErrors(filePath: string, code: string) {
  const [result] = await eslint.lintText(code, { filePath });
  return (result?.messages ?? []).filter((m) => m.message.includes('Forbidden dependencies'));
}

/** docs/architecture.md, Forbidden dependencies, 6: `public-quote` → `app`. */
describe('import boundaries', () => {
  // ESLint loads its type-aware setup on the first lint; do it once here so each case's time limit
  // measures that case's own lint only (B-27).
  beforeAll(async () => {
    await eslint.lintText('export {};', { filePath: 'src/shared/warm-up.ts' });
  }, 30_000);

  it.each([
    "import { AppShell } from '../app/AppShell';\nAppShell();",
    "import '../app';",
    "export { AppShell } from '../../src/app/AppShell';",
    "void import('../app/AppShell');",
    'void import(`../app/AppShell`);',
    "void import('../a' + 'pp/AppShell');",
    "import.meta.glob('../app/*.tsx');",
  ])('refuses %j in the public page and in shared code', async (code) => {
    expect(await boundaryErrors('src/public-quote/page.ts', code)).toHaveLength(1);
    expect(await boundaryErrors('src/shared/helper.ts', code)).toHaveLength(1);
  });

  it('allows shared code in the public page', async () => {
    const code = "import { strings } from '../shared/strings.tr';\nexport default strings;";
    expect(await boundaryErrors('src/public-quote/page.ts', code)).toHaveLength(0);
  });
});
