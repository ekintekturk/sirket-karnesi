import js from '@eslint/js';
import reactHooks from 'eslint-plugin-react-hooks';
import globals from 'globals';
import tseslint from 'typescript-eslint';

const message =
  'The public page must not reach internal app modules (docs/architecture.md, Forbidden dependencies).';

export default tseslint.config(
  { ignores: ['dist', 'src/shared/api/schema.d.ts'] },
  js.configs.recommended,
  ...tseslint.configs.strict,
  reactHooks.configs.flat['recommended-latest'],
  { languageOptions: { globals: globals.browser } },
  {
    // `shared` is included: through it the public page would reach `app` all the same.
    files: ['src/public-quote/**', 'src/shared/**'],
    rules: {
      'no-restricted-imports': ['error', { patterns: [{ regex: '(^|/)app(/|$)', message }] }],
      'no-restricted-syntax': [
        'error',
        { selector: 'ImportExpression[source.value=/(^|\\u002F)app(\\u002F|$)/]', message },
        // Only a plain string can be judged; a template or an expression could hide the target.
        { selector: "ImportExpression:not([source.type='Literal'])", message },
        { selector: "CallExpression[callee.object.type='MetaProperty']", message },
      ],
    },
  },
);
