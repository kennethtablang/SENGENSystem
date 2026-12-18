/* Makes a picture smaller on the student's own device before it is uploaded: a phone photo is often
   5 to 10 MB, over the server's limit and slow on mobile data. PDFs and small pictures go as they are. */

export const PHOTO = { longestSide: 1920, quality: 0.8 };
/** A photographed paper keeps about 200 dots per inch on A4, so small print and signatures stay readable. */
export const DOCUMENT = { longestSide: 2400, quality: 0.85 };

const SMALL_ENOUGH = 300 * 1024;

/**
 * Returns a smaller JPEG of the picture, or the same file when it is not a picture, is already small,
 * would not get noticeably smaller, or can't be read here (the server then checks it as usual).
 */
export async function compressImage(file, { longestSide, quality } = PHOTO) {
    if (!file || !/^image\/(jpeg|png)$/.test(file.type) || file.size <= SMALL_ENOUGH) return file;

    let picture;
    try {
        // from-image: a photo taken sideways comes out upright.
        picture = await createImageBitmap(file, { imageOrientation: 'from-image' });
        const scale = Math.min(1, longestSide / Math.max(picture.width, picture.height));
        const canvas = document.createElement('canvas');
        canvas.width = Math.round(picture.width * scale);
        canvas.height = Math.round(picture.height * scale);
        const pen = canvas.getContext('2d');
        pen.fillStyle = '#fff'; // JPEG has no transparency; without this it would turn black
        pen.fillRect(0, 0, canvas.width, canvas.height);
        pen.imageSmoothingQuality = 'high';
        pen.drawImage(picture, 0, 0, canvas.width, canvas.height);
        const smaller = await new Promise(resolve => canvas.toBlob(resolve, 'image/jpeg', quality));
        if (smaller?.type !== 'image/jpeg' || smaller.size > file.size * 0.9) return file;
        return new File([smaller], `${file.name.replace(/\.[^.]*$/, '') || 'photo'}.jpg`, { type: 'image/jpeg' });
    } catch {
        return file;
    } finally {
        picture?.close();
    }
}
