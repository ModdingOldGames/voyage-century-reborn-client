from carv import *
import shutil
cap('plain',middle=False); cap('plain',True,middle=False)   # owner's choice: V1 without the two middle ornaments
for n in('side_plain','name_plain'): shutil.copy(O+n+'.png',O+n+'b.png')
a=np.asarray(Image.open(O+'top_plain.png')).astype(int);b=np.asarray(Image.open(O+'top_plainb.png')).astype(int);d=np.abs(a-b).max((0,2))>0
c=np.asarray(Image.open(O+'bot_plain.png')).astype(int);e=np.asarray(Image.open(O+'bot_plainb.png')).astype(int);f=np.abs(c-e).max((0,2))>0
print('changed columns (window units): top',[x/K-OV for x in(np.where(d)[0].min(),np.where(d)[0].max())],'bottom',[x/K-OV for x in(np.where(f)[0].min(),np.where(f)[0].max())])
