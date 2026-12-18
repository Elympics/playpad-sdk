/**
 * Downloads a replay file for the game and hands the bytes to C#, decompressing gzip on the way.
 * Called from `WebGlReplayFileFetcher`. The callback `(requestId, dataPtr, length, errorPtr)` is called synchronously and
 * C# copies what it needs before it returns: dataPtr is 0 on failure, and then errorPtr holds the message.
 * @typedef {{
 *   ElympicsPlayPadFetchReplayFile: (urlPtr: number, requestId: number, callback: number) => void,
 * }} ElympicsPlayPadReplayFiles
 */

/** @type {ElympicsPlayPadReplayFiles} */
const elympicsplaypadreplayfiles = {
  // biome-ignore lint/complexity/useArrowFunction: Emscripten library functions are plain functions.
  ElympicsPlayPadFetchReplayFile: function (urlPtr, requestId, callback) {
    const url = UTF8ToString(urlPtr);

    let isReported = false;

    const report = function (/** @type {Uint8Array | null} */ bytes, /** @type {string} */ errorText) {
      if (isReported) return;
      let dataPtr = 0;
      let errorPtr = 0;
      let length = 0;
      try {
        if (bytes) {
          length = bytes.length;
          dataPtr = _malloc(length > 0 ? length : 1);
          if (dataPtr === 0) {
            bytes = null;
            errorText = "Out of memory";
          } else {
            HEAPU8.set(bytes, dataPtr);
          }
        }
        if (!bytes) {
          const size = lengthBytesUTF8(errorText) + 1;
          errorPtr = _malloc(size);
          if (errorPtr !== 0) stringToUTF8(errorText, errorPtr, size);
        }
        isReported = true;
        {{{ makeDynCall('viiii', 'callback') }}}(requestId, dataPtr, length, errorPtr);
      } finally {
        if (dataPtr) _free(dataPtr);
        if (errorPtr) _free(errorPtr);
      }
    };

    const download = async function () {
      const response = await fetch(url);
      if (!response.ok) throw new Error("HTTP " + response.status + " for " + url);
      let bytes = new Uint8Array(await response.arrayBuffer());
      if (bytes.length >= 2 && bytes[0] === 0x1f && bytes[1] === 0x8b) {
        if (typeof DecompressionStream === "undefined") throw new Error("This browser can't decompress gzip.");
        const stream = new Blob([bytes]).stream().pipeThrough(new DecompressionStream("gzip"));
        bytes = new Uint8Array(await new Response(stream).arrayBuffer());
      }
      return bytes;
    };

    download()
      .then(function (bytes) {
        report(bytes, "");
      })
      .catch(function (/** @type {unknown} */ error) {
        report(null, error instanceof Error ? error.message : String(error));
      });
  },
};

mergeInto(LibraryManager.library, elympicsplaypadreplayfiles);
