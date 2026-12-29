"""Check that every APK runtime ABI ships OpenAL Soft and no legacy audio engine."""
import sys
import zipfile

with zipfile.ZipFile(sys.argv[1]) as apk:
    names = set(apk.namelist())
    abis = {name.split('/')[1] for name in names if name.startswith('lib/') and name.endswith('/libcoreclr.so')}
    if not abis:
        sys.exit('No CoreCLR native libraries were found in the APK.')
    for name in (f'lib/{abi}/libopenal.so' for abi in sorted(abis)):
        if name not in names:
            sys.exit(f'The APK is missing {name}.')
    if any(name.lower().rsplit('/', 1)[-1] in {'libfmod.so', 'fmod.jar'} for name in names):
        sys.exit('Unexpected legacy audio library in the APK.')
    if 'assets/licenses/AUDIO-NOTICES.txt' not in names:
        sys.exit('The APK is missing its audio notices.')
    print('OpenAL Soft is present for ' + ', '.join(sorted(abis)) + '.')
