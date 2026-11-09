module.exports = {
  env: { browser: true, es2021: true, node: true },
  parser: '@typescript-eslint/parser',
  extends: [
    'eslint:recommended',
    'plugin:react/recommended',
    'plugin:react-hooks/recommended',
    'plugin:@typescript-eslint/recommended',
    'plugin:react/jsx-runtime'
  ],
  parserOptions: {
    ecmaVersion: 'latest',
    ecmaFeatures: { jsx: true },
    sourceType: 'module'
  },
  plugins: ['react', 'react-hooks', 'react-refresh', '@typescript-eslint'],
  settings: { react: { version: 'detect' } },
  ignorePatterns: ['.react-router', 'build'],
  overrides: [
    {
      files: ['app/components/ui/**'],
      rules: { 'react-refresh/only-export-components': 'off' }
    }
  ],
  rules: {
    '@typescript-eslint/no-empty-function': 'off',
    '@typescript-eslint/no-explicit-any': 'off',
    'react/prop-types': 'off',
    'react-refresh/only-export-components': [
      'warn',
      { allowConstantExport: true }
    ]
  }
};
