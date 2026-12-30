#!/bin/bash
# Builds and signs Hubby.apk without Gradle: aapt2 -> javac -> d8 -> zipalign -> apksigner.
#   bash build.sh 1.0.0 1        (version, version number: each release needs a higher number)
set -e
cd "$(dirname "$0")"; ROOT=$(cd .. && pwd -W); BT="$ROOT/sdk/build-tools/android-16"; JAR="$ROOT/sdk/platforms/android-36/android.jar"
NAME=$1; CODE=$2; DEBUG=$3; rm -rf build; mkdir -p build/gen/cc/rovex/hubby build/classes build/dex
echo "package cc.rovex.hubby; final class BuildInfo { static final String VERSION = \"$NAME\"; }" > build/gen/cc/rovex/hubby/BuildInfo.java
"$BT/aapt2.exe" compile --dir res -o build/res.zip
"$BT/aapt2.exe" link -o build/base.apk -I "$JAR" --manifest AndroidManifest.xml --java build/gen --min-sdk-version 24 --target-sdk-version 36 --version-code $CODE --version-name $NAME $DEBUG build/res.zip
javac -nowarn -Xlint:-options -encoding UTF-8 -source 17 -target 17 -XDstringConcat=inline -cp "$JAR" -d build/classes $(find src build/gen -name '*.java')
java -cp "$BT/lib/d8.jar" com.android.tools.r8.D8 --release --min-api 24 --lib "$JAR" --output build/dex $(find build/classes -name '*.class')
cp build/base.apk build/full.apk; (cd build/dex && "$JAVA_JAR" uf ../full.apk classes.dex)
"$BT/zipalign.exe" -f -p 4 build/full.apk build/aligned.apk
KEY="$USERPROFILE/.hubby"
java -jar "$BT/lib/apksigner.jar" sign --ks "$KEY/android-key.p12" --ks-type PKCS12 --ks-key-alias hubby --ks-pass "file:$KEY/android-key.password.txt" --out ${OUT:-Hubby.apk} build/aligned.apk
java -jar "$BT/lib/apksigner.jar" verify --min-sdk-version 24 --print-certs ${OUT:-Hubby.apk} | head -4
ls -la ${OUT:-Hubby.apk}
